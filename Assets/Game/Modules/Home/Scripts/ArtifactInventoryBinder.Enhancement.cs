using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed partial class ArtifactInventoryBinder
    {
        private const int EnhancementSlots = 20;
        private readonly List<ArtifactInventoryMaterial> ingredients = new List<ArtifactInventoryMaterial>();
        private readonly List<ArtifactInventoryMaterial> availableMaterials = new List<ArtifactInventoryMaterial>();
        private readonly List<ArtifactInventoryCardBinder> materialRows = new List<ArtifactInventoryCardBinder>();
        private readonly Dictionary<string, (string id, ArtifactInventoryMaterial[] inputs)> unresolvedEnhancements =
            new Dictionary<string, (string, ArtifactInventoryMaterial[])>();
        private BindingMap enhancementPage;
        private ArtifactUpLayout enhancementLayout;
        private ScrollRect materialList, ingredientTray;
        private readonly RectTransform[] ingredientTiles = new RectTransform[EnhancementSlots];
        private float trayHeight;
        private BindingScope enhancementOwner;
        private ArtifactInventoryItem enhancementTarget;
        private bool sortMaterialsByLevel;
        private string enhancementMessage;
        private float enhancementStart, successTime = float.NegativeInfinity, materialWidth;
        private RectTransform[] rotatingRunes;
        private Image runeGlow, successFlash, targetFlash, previewFill;
        private readonly Image[] materialFlashes = new Image[EnhancementSlots];
        private NotificationBadgeBinder nameBadge, levelBadge, gainBadge;
        private RectTransform nameBadgeRoot;
        private GameText experienceGain;
        private readonly Image[] targetStars = new Image[5];
        private Image surgeRing;
        private Sprite experienceStamp, flashArt;
        private float materialAddedAt = float.NegativeInfinity;
        private int flashedMaterials;
        private readonly UiAudioPlayback.OneShots forgeSounds = new UiAudioPlayback.OneShots();
        private AudioSource forgeAudio;
        private Material slotLight, dialLight, coreLight;
        private bool finishPending;
        private bool awaitingEnhancement;
        private const float ChargeHold = 1.10f;
        private const int SparksPerSlot = 4;
        private readonly Image[,] sparks = new Image[EnhancementSlots, SparksPerSlot + 1];
        private readonly Vector2[] emissionPoints = new Vector2[EnhancementSlots];
        private readonly Image[] orbit = new Image[18];
        private bool EnhancementOpen => enhancementTarget != null;
        private T EnhancementControl<T>(string key) where T : UnityEngine.Object => enhancementPage.Require<T>(key);

        private void BindEnhancement(BindingScope scope)
        {
            enhancementOwner = scope;
            enhancementPage = ui.Get<BindingMap>("Enhancement");
            enhancementLayout = enhancementPage.GetComponent<ArtifactUpLayout>();
            if (!enhancementLayout) throw new InvalidOperationException("神器强化缺少语义布局。");
            materialList = EnhancementControl<ScrollRect>("candidates");
            ingredientTray = EnhancementControl<ScrollRect>("tray");
            rotatingRunes = new[] { "star_01", "star_02", "star_03", "panta_in", "stone", "stone_glow" }
                .Select(EnhancementControl<RectTransform>).ToArray();
            runeGlow = EnhancementControl<Image>("glow");
            successFlash = EnhancementControl<Image>("success");
            targetFlash = EnhancementControl<Image>("targetFlash");
            previewFill = EnhancementControl<Image>("previewFill");
            experienceGain = EnhancementControl<GameText>("experienceGain");
            var namePlate = EnhancementControl<BindingMap>("nameBadge");
            nameBadgeRoot = (RectTransform)namePlate.transform;
            nameBadge = new NotificationBadgeBinder(namePlate);
            levelBadge = new NotificationBadgeBinder(EnhancementControl<BindingMap>("levelBadge"));
            gainBadge = new NotificationBadgeBinder(EnhancementControl<BindingMap>("gainBadge"));
            for (int i = 0; i < targetStars.Length; i++) targetStars[i] = EnhancementControl<Image>("star" + i);
            surgeRing = EnhancementControl<Image>("surgeRing");
            experienceStamp = EnhancementControl<Image>("gainStamp").sprite;
            flashArt = EnhancementControl<Image>("materialFlash0").sprite;
            EnhancementControl<GameButton>("back").FeedbackSound = GameUiFeedback.Sound.PageBack;
            EnhancementControl<GameButton>("submit").FeedbackSound = GameUiFeedback.Sound.Confirm;
            BindAction(scope, EnhancementControl<GameButton>("back"), _ => { BackEnhancement(); return Task.CompletedTask; });
            BindAction(scope, EnhancementControl<GameButton>("submit"), SubmitEnhancementAsync);
            BindAction(scope, EnhancementControl<GameButton>("sort"), _ =>
            {
                if (busy) return Task.CompletedTask;
                sortMaterialsByLevel = !sortMaterialsByLevel;
                materialList.content.anchoredPosition = Vector2.zero;
                RefreshEnhancement();
                return Task.CompletedTask;
            });
            for (int i = 0; i < EnhancementSlots; i++)
            {
                int index = i;
                var remove = EnhancementControl<GameButton>("remove" + i);
                remove.FeedbackSound = GameUiFeedback.Sound.Silent;
                ingredientTiles[i] = (RectTransform)remove.transform;
                materialFlashes[i] = EnhancementControl<Image>("materialFlash" + i);
                BindAction(scope, remove, _ =>
                {
                    if (CanEditEnhancement() && index < ingredients.Count)
                    {
                        ingredients.RemoveAt(index);
                        PlayForge("slotOutSound");
                        ClearMaterialFeedback();
                        enhancementMessage = null;
                        RefreshEnhancement();
                    }
                    return Task.CompletedTask;
                });
            }
            materialList.onValueChanged.AddListener(ScrollMaterials);
            Canvas.willRenderCanvases += AnimateEnhancement;
            scope.Add(() =>
            {
                Canvas.willRenderCanvases -= AnimateEnhancement;
                forgeSounds.FadeOut();
                if (successFlash && materialFlashes.All(flash => flash)) ResetFlashes();
                foreach (var spark in sparks)
                    if (spark) UnityEngine.Object.Destroy(spark.gameObject);
                foreach (var point in orbit)
                    if (point) UnityEngine.Object.Destroy(point.gameObject);
                if (dialLight)
                {
                    if (surgeRing) surgeRing.material = successFlash ? successFlash.material : null;
                    if (targetFlash) targetFlash.material = successFlash ? successFlash.material : null;
                    UnityEngine.Object.Destroy(dialLight);
                    UnityEngine.Object.Destroy(coreLight);
                }
                if (slotLight)
                {
                    foreach (var flash in materialFlashes)
                        if (flash) flash.material = successFlash ? successFlash.material : null;
                    UnityEngine.Object.Destroy(slotLight);
                }
                if (materialList) materialList.onValueChanged.RemoveListener(ScrollMaterials);
                foreach (var row in materialRows)
                    if (row.Root) UnityEngine.Object.Destroy(row.Root.gameObject);
                materialRows.Clear();
                enhancementTarget = null;
                unresolvedEnhancements.Clear();
            });
        }

        private Task OpenEnhancementAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (busy || selected == null) return Task.CompletedTask;
            enhancementTarget = selected;
            ingredients.Clear();
            bool retry = unresolvedEnhancements.TryGetValue(selected.instanceId, out var prior);
            if (retry) ingredients.AddRange(prior.inputs);
            enhancementMessage = retry ? "action_failed" : null;
            enhancementStart = Time.unscaledTime;
            ClearMaterialFeedback();
            materialList.StopMovement();
            materialList.content.anchoredPosition = Vector2.zero;
            ingredientTray.StopMovement();
            ingredientTray.content.anchoredPosition = Vector2.zero;
            Refresh(false);
            return Task.CompletedTask;
        }

        private bool BackEnhancement()
        {
            if (!EnhancementOpen) return false;
            if (busy) return true;
            selected = enhancementTarget;
            forgeSounds.FadeOut();
            ClearMaterialFeedback();
            enhancementTarget = null;
            ingredients.Clear();
            Refresh(false);
            return true;
        }

        private bool CanEditEnhancement() => EnhancementOpen && !busy && !unresolvedEnhancements.ContainsKey(enhancementTarget.instanceId);

        private (int Experience, int Breaks, bool Valid) EnhancementPreview()
        {
            int experience = 0, breaks = enhancementTarget.limitBreaks;
            bool valid = true;
            var catalog = art.Catalog;
            bool HasRoom() => enhancementTarget.experience + experience < catalog.ExperienceForLevel(15 + 3 * Mathf.Min(5, breaks));
            foreach (var material in ingredients)
            {
                if (material.kind == "bottle")
                {
                    if (!art.Find(enhancementTarget.templateId).template.CanUseBottle) valid = false;
                    breaks += material.quantity;
                }
                else if (material.kind == "artifact")
                {
                    var item = FindIngredient(material.instanceId);
                    if (item == null) continue;
                    if (item.templateId == enhancementTarget.templateId) ++breaks;
                    else if (!HasRoom()) valid = false;
                    experience += catalog.MaterialExperience(art.Find(item.templateId).template.Stars, item.experience);
                }
                else
                    for (int i = 0; i < material.quantity; i++)
                    {
                        if (!HasRoom()) valid = false;
                        experience += catalog.CharmExperience(material.kind);
                    }
                if (breaks > 5) valid = false;
            }
            return (experience, breaks, valid);
        }

        private bool CanAddEnhancement(ArtifactInventoryMaterial material, (int Experience, int Breaks, bool Valid) preview)
        {
            if (!preview.Valid) return false;
            if (material.kind == "bottle")
                return preview.Breaks < 5 && art.Find(enhancementTarget.templateId).template.CanUseBottle;
            if (material.kind == "artifact" && FindIngredient(material.instanceId)?.templateId == enhancementTarget.templateId)
                return preview.Breaks < 5;
            return enhancementTarget.experience + preview.Experience < art.Catalog.ExperienceForLevel(15 + 3 * Mathf.Min(5, preview.Breaks));
        }

        private void RefreshEnhancement()
        {
            if (!enhancementPage) return;
            enhancementPage.gameObject.SetActive(active && EnhancementOpen);
            if (!active || !EnhancementOpen) return;
            var target = enhancementTarget;
            var entry = art.Find(target.templateId);
            var template = entry.template;
            var catalog = art.Catalog;
            var preview = EnhancementPreview();
            int experience = preview.Experience, breaks = preview.Breaks;
            int cap = 15 + 3 * Mathf.Min(5, breaks);
            int nextExp = Math.Min(catalog.ExperienceForLevel(cap), target.experience + experience);
            int nextLevel = catalog.LevelForExperience(nextExp, Math.Min(5, breaks));
            int currentLevelStart = catalog.ExperienceForLevel(target.level);
            int required = catalog.ExperienceForLevel(Math.Min(cap, target.level + 1)) - currentLevelStart;
            void Value(string key, string value) => EnhancementControl<GameText>(key).text = value;
            void Change(string key, int current, int next)
            {
                Value(key, current.ToString(CultureInfo.InvariantCulture));
                Value(key + "Gain", next > current ? (next - current).ToString(CultureInfo.InvariantCulture) : "");
                EnhancementControl<Image>(key + "Arrow").enabled = next > current;
            }
            Value("grade", Local("materialRarity" + template.Stars));
            EnhancementControl<GameText>("grade").color = template.Stars switch
            {
                5 => new Color32(255, 92, 47, 255), 4 => new Color32(225, 105, 230, 255), _ => new Color32(77, 179, 235, 255)
            };
            Value("name", template.Name);
            SetImage(EnhancementControl<Image>("portrait"), entry.combatIcon);
            Value("level", target.level > 0 ? Plus(target.level) : "");
            EnhancementControl<Image>("targetLock").enabled = target.locked;
            for (int i = 0; i < targetStars.Length; i++)
            {
                targetStars[i].enabled = i < template.Stars;
                targetStars[i].rectTransform.anchoredPosition = new Vector2((i - (template.Stars - 1) * .5f) * 27, -75);
            }
            nameBadge.Set(false, target.level, 30);
            levelBadge.Set(false, target.level, 30);
            var name = EnhancementControl<GameText>("name");
            nameBadgeRoot.anchoredPosition = new Vector2(Mathf.Clamp(name.GetPreferredValues(template.Name).x - name.margin.z + 7,
                0, Mathf.Max(0, name.rectTransform.rect.width - nameBadgeRoot.rect.width)), -3);
            Change("attack", template.AttackAt(target.level), template.AttackAt(nextLevel));
            Change("health", template.HealthAt(target.level), template.HealthAt(nextLevel));
            Change("cap", 15 + 3 * target.limitBreaks, cap);
            Value("rank", Format("skillRank", 1 + target.level / 3));
            Value("skill", template.DescriptionAt(target.level));
            bool skillChanges = nextLevel / 3 > target.level / 3;
            EnhancementControl<Image>("nextRule").enabled = skillChanges;
            EnhancementControl<Image>("nextArrow").enabled = skillChanges;
            Value("nextRank", skillChanges ? Format("skillRank", 1 + nextLevel / 3) : "");
            Value("nextSkill", skillChanges ? template.DescriptionAt(nextLevel) : "");
            Value("exp", Format("expProgress", (nextExp - currentLevelStart).ToString("N0"), required.ToString("N0")));
            Value("gain", nextLevel > target.level ? Plus(nextLevel - target.level) : "");
            gainBadge.Set(false, nextLevel - target.level, 30);
            // The gold portion represents owned XP, with the pending increase behind it.
            float Fraction(int xp) => required <= 0 ? 1 : Mathf.Clamp01((float)(xp - currentLevelStart) / required);
            EnhancementControl<RectTransform>("fill").localScale = new Vector3(Fraction(target.experience), 1, 1);
            previewFill.enabled = nextExp > target.experience;
            previewFill.rectTransform.localScale = new Vector3(Fraction(nextExp), 1, 1);
            Value("balance", (snapshot.materials?.gold ?? 0).ToString("N0"));
            Value("cost", catalog.EnhancementCost(experience).ToString("N0"));
            string status = enhancementMessage ?? (preview.Valid ? null : "experienceCap");
            Value("status", status == null ? "" : Local(status));
            EnhancementControl<GameButton>("submit").interactable = !busy &&
                (preview.Valid || unresolvedEnhancements.ContainsKey(target.instanceId));
            Value("sortLabel", Local(sortMaterialsByLevel ? "sort_enhancement" : "sort_rarity"));
            int consumedInstances = ingredients.Count(input => input.kind == "artifact");
            Value("capacity", Format("capacity", snapshot.used - consumedInstances, snapshot.capacity));
            for (int i = 0; i < 5; i++) EnhancementControl<Image>("break" + i).enabled = i < breaks;
            for (int i = 0; i < EnhancementSlots; i++)
                SetImage(EnhancementControl<Image>("material" + i), i < ingredients.Count ? IngredientIcon(ingredients[i]) : null);
            ArrangeIngredientTray();
            availableMaterials.Clear();
            foreach (string kind in new[] { "epicCharm", "greaterCharm", "lesserCharm", "bottle" })
                if (Amount(kind) > ingredients.Count(input => input.kind == kind) && (kind != "bottle" || template.CanUseBottle && breaks < 5))
                    availableMaterials.Add(new ArtifactInventoryMaterial { kind = kind });
            var eligible = snapshot.artifacts.Where(item => item.instanceId != target.instanceId && !HasWearer(item) && !item.locked &&
                art.Find(item.templateId) != null &&
                (item.templateId != target.templateId || breaks < 5) && !ingredients.Any(input => input.instanceId == item.instanceId));
            var ordered = sortMaterialsByLevel ? eligible.OrderByDescending(item => item.level) :
                eligible.OrderByDescending(item => art.Find(item.templateId).template.Stars).ThenByDescending(item => item.level);
            availableMaterials.AddRange(ordered.Select(item => new ArtifactInventoryMaterial { kind = "artifact", instanceId = item.instanceId }));
            ArrangeMaterialList();
        }

        private ArtifactInventoryItem FindIngredient(string id) => snapshot.artifacts.FirstOrDefault(item => item.instanceId == id);

        private void ArrangeIngredientTray()
        {
            trayHeight = ingredientTray.viewport.rect.height;
            int rows = Mathf.Max(2, (ingredients.Count + 4) / 5);
            float rowHeight = trayHeight / 2f;
            ingredientTray.content.sizeDelta = new Vector2(0, rows * rowHeight);
            for (int i = 0; i < ingredientTiles.Length; i++)
            {
                ingredientTiles[i].gameObject.SetActive(i < rows * 5);
            }
            enhancementLayout.ArrangeTray();
            ingredientTray.vertical = rows > 2;
            ingredientTray.content.anchoredPosition = new Vector2(0,
                Mathf.Clamp(ingredientTray.content.anchoredPosition.y, 0, (rows - 2) * rowHeight));
        }

        private Sprite IngredientIcon(ArtifactInventoryMaterial material)
        {
            if (material.kind != "artifact") return EnhancementControl<Image>(material.kind).sprite;
            var item = FindIngredient(material.instanceId);
            return item == null ? null : art.Find(item.templateId)?.combatIcon;
        }

        private void ArrangeMaterialList()
        {
            materialWidth = Mathf.Max(1f, materialList.viewport.rect.width);
            float height = materialWidth * 142f / 358f;
            materialList.content.sizeDelta = new Vector2(0, availableMaterials.Count * height);
            var offset = materialList.content.anchoredPosition;
            offset.y = Mathf.Clamp(offset.y, 0, Mathf.Max(0, materialList.content.sizeDelta.y - materialList.viewport.rect.height));
            materialList.content.anchoredPosition = offset;
            DrawMaterialRows();
        }

        private void ScrollMaterials(Vector2 _) { if (!busy && EnhancementOpen && materialWidth > 1) DrawMaterialRows(); }

        private void DrawMaterialRows()
        {
            if (materialWidth <= 1) return;
            var preview = EnhancementPreview();
            float stride = materialWidth * 142f / 358f;
            int first = Mathf.Max(0, Mathf.FloorToInt(materialList.content.anchoredPosition.y / stride) - 1);
            int count = Mathf.Clamp(availableMaterials.Count - first, 0, Mathf.CeilToInt(materialList.viewport.rect.height / stride) + 3);
            for (int i = 0; i < count; i++)
            {
                if (i == materialRows.Count)
                {
                    var row = new ArtifactInventoryCardBinder(UnityEngine.Object.Instantiate(ui.Get<GameObject>("Card"), materialList.content, false));
                    materialRows.Add(row);
                    row.Button.FeedbackSound = GameUiFeedback.Sound.Silent;
                    BindAction(enhancementOwner, row.Button, _ =>
                    {
                        if (!CanEditEnhancement()) return Task.CompletedTask;
                        var material = availableMaterials.FirstOrDefault(choice => global::AstralOath.Client.Core.NodeLabel.Format((choice.instanceId ?? choice.kind)) == row.Root.name);
                        if (material == null) return Task.CompletedTask;
                        var current = EnhancementPreview();
                        if (!CanAddEnhancement(material, current))
                        {
                            enhancementMessage = "experienceCap";
                            RefreshEnhancement();
                            return Task.CompletedTask;
                        }
                        if (ingredients.Count == EnhancementSlots) enhancementMessage = "maxMaterials";
                        else
                        {
                            ClearMaterialFeedback();
                            ingredients.Add(material);
                            PlayForge("slotInSound");
                            enhancementMessage = null;
                            int added = EnhancementPreview().Experience - current.Experience;
                            if (added > 0) experienceGain.text = GameText.Format(locale, "home.gear.enhance.experienceGain", added.ToString("N0"));
                            materialAddedAt = Time.unscaledTime;
                        }
                        RefreshEnhancement();
                        ingredientTray.verticalNormalizedPosition = 0;
                        return Task.CompletedTask;
                    });
                }
                var card = materialRows[i];
                var material = availableMaterials[first + i];
                card.Root.anchorMin = card.Root.anchorMax = card.Root.pivot = new Vector2(0, 1);
                card.Root.sizeDelta = new Vector2(materialWidth, materialWidth * (135f / 358f));
                card.Root.anchoredPosition = new Vector2(0, -(first + i) * stride);
                if (material.kind == "artifact")
                {
                    var item = FindIngredient(material.instanceId);
                    var entry = art.Find(item.templateId);
                    int role = Array.IndexOf(FilterClasses, entry.template.HeroClass);
                    card.Display(item, entry, role > 0 ? classIcons[role] : null, ArtifactSkillLevel(item), false);
                }
                else
                {
                    int remaining = Amount(material.kind) - ingredients.Count(input => input.kind == material.kind);
                    card.DisplayMaterial(material.kind, IngredientIcon(material),
                        material.kind == "bottle" ? null : EnhancementControl<Image>(material.kind + "Banner").sprite,
                        Local(material.kind), remaining.ToString(CultureInfo.InvariantCulture));
                }
                card.Button.interactable = CanEditEnhancement() && CanAddEnhancement(material, preview);
            }
            for (int i = count; i < materialRows.Count; i++) materialRows[i].Root.gameObject.SetActive(false);
        }

        private async Task SubmitEnhancementAsync(CancellationToken token)
        {
            if (busy || !EnhancementOpen) return;
            if (ingredients.Count == 0)
            {
                enhancementMessage = "materialNeeded";
                RefreshEnhancement();
                return;
            }
            string target = enhancementTarget.instanceId;
            if (!unresolvedEnhancements.TryGetValue(target, out var request))
            {
                if (!EnhancementPreview().Valid)
                {
                    enhancementMessage = "experienceCap";
                    RefreshEnhancement();
                    return;
                }
                unresolvedEnhancements[target] = request = (Guid.NewGuid().ToString("N"), ingredients.ToArray());
            }
            busy = true;
            try
            {
                enhancementMessage = null;
                EnhancementControl<GameText>("status").text = string.Empty;
                EnhancementControl<GameButton>("submit").interactable = false;
                for (int i = 0; i < request.inputs.Length; i++) EnhancementControl<Image>("material" + i).enabled = false;
                BeginEnhancementFeedback(request.inputs.Length);
                awaitingEnhancement = true;
                snapshot = await api.EnhanceAsync(target, request.id, request.inputs, token);
                token.ThrowIfCancellationRequested();
                awaitingEnhancement = false;
                unresolvedEnhancements.Remove(target);
                enhancementTarget = selected = FindIngredient(target);
                ingredients.Clear();
                enhancementMessage = null;
                if (!token.IsCancellationRequested && EnhancementOpen && enhancementPage.isActiveAndEnabled)
                {
                    // 回执前只聚光，慢网时从蓄力末尾继续，快网时保持原有时长。
                    float played = Mathf.Clamp(Time.unscaledTime - successTime, 0, ChargeHold);
                    successTime = Time.unscaledTime - played;
                    await Task.Delay(TimeSpan.FromSeconds(1.85f - played), token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (ArtifactRequestException error)
            {
                if ((int)error.Status < 500) unresolvedEnhancements.Remove(target);
                enhancementMessage = error.Code == "artifact_material_insufficient" ? "insufficient"
                    : error.Code == "artifact_enhancement_cap" ? "experienceCap" : "action_failed";
            }
            catch (System.IO.IOException) { enhancementMessage = "action_failed"; }
            catch (System.Net.Http.HttpRequestException) { enhancementMessage = "action_failed"; }
            finally
            {
                if (awaitingEnhancement)
                {
                    awaitingEnhancement = false;
                    if (!token.IsCancellationRequested)
                    {
                        forgeSounds.FadeOut();
                        ClearMaterialFeedback();
                    }
                }
                busy = false;
            }
            if (token.IsCancellationRequested) return;
            Refresh(false);
            onChanged();
        }

        private void ClearMaterialFeedback()
        {
            finishPending = false;
            materialAddedAt = successTime = float.NegativeInfinity;
            experienceGain.text = string.Empty;
            ResetFlashes();
        }

        private void ResetFlashes()
        {
            for (int i = 0; i < flashedMaterials; i++)
            {
                var flash = materialFlashes[i];
                flash.color = Color.clear;
                flash.sprite = flashArt;
                flash.material = successFlash.material;
                flash.preserveAspect = false;
                flash.rectTransform.localScale = Vector3.one;
                flash.rectTransform.anchoredPosition = Vector2.zero;
                for (int j = 0; j <= SparksPerSlot; ++j)
                    if (sparks[i,j]) sparks[i,j].enabled = false;
            }
            flashedMaterials = 0;
        }

        private void PlayForge(string key)
        {
            // The equipment page stores the clip references but is inactive here. Give the
            // artifact window its own live audio owner so it closes only its own voices.
            if (!forgeAudio && !enhancementPage.TryGetComponent(out forgeAudio))
            {
                forgeAudio = enhancementPage.gameObject.AddComponent<AudioSource>();
                forgeAudio.playOnAwake = false;
                forgeAudio.spatialBlend = 0;
            }
            forgeSounds.Play(forgeAudio, ui.Forge.Require<AudioSource>(key).clip);
        }

        private void BeginEnhancementFeedback(int count)
        {
            ClearMaterialFeedback();
            if (!slotLight)
            {
                slotLight = new Material(successFlash.material);
                slotLight.SetFloat("_Silhouette", 1);
                slotLight.SetFloat("_Energy", 4.2f);
                dialLight = new Material(successFlash.material);
                dialLight.SetFloat("_Energy", 2.35f);
                coreLight = new Material(successFlash.material);
                coreLight.SetFloat("_Energy", 8f);
                surgeRing.material = dialLight;
                targetFlash.material = coreLight;
                targetFlash.transform.SetAsLastSibling();
            }
            // Retain the actual hexagonal slots. Glints are emitted at their visible
            // positions on the page so the tray's ScrollRect cannot clip their flight.
            var layer = (RectTransform)enhancementPage.transform;
            var prototype = ui.Forge.Require<BindingMap>("burst0").Require<Image>("spark0");
            for (int i = 0; i < orbit.Length; i++)
            {
                if (orbit[i]) continue;
                var point = orbit[i] = UnityEngine.Object.Instantiate(prototype, layer, false);
                point.raycastTarget = point.enabled = false;
                point.sprite = null;
                point.material = dialLight;
                point.rectTransform.anchorMin = point.rectTransform.anchorMax = layer.pivot;
                point.rectTransform.sizeDelta = Vector2.one * (3 + i % 4);
            }
            var viewport = ingredientTray.viewport;
            for (int i = 0; i < count; ++i)
            {
                var tile = ingredientTiles[i];
                var world = tile.TransformPoint(tile.rect.center);
                if (!viewport.rect.Contains(viewport.InverseTransformPoint(world))) continue;
                emissionPoints[i] = layer.InverseTransformPoint(world);
                var flash = materialFlashes[i];
                flash.sprite = tile.GetComponent<Image>().sprite;
                flash.material = slotLight;
                flash.preserveAspect = true;
                // The last image is the diffuse halo outside the consumed hexagon.
                for (int j = 0; j <= SparksPerSlot; ++j)
                {
                    if (!sparks[i,j])
                    {
                        var spark = sparks[i,j] = UnityEngine.Object.Instantiate(prototype, layer, false);
                        spark.name = "ForgeSpark" + (i * SparksPerSlot + j);
                        spark.raycastTarget = false;
                        spark.rectTransform.anchorMin = spark.rectTransform.anchorMax = layer.pivot;
                        spark.material = dialLight;
                        spark.rectTransform.sizeDelta = Vector2.one * 23;
                        if (j == SparksPerSlot)
                        {
                            spark.sprite = flashArt;
                            spark.rectTransform.sizeDelta = Vector2.one * 235;
                        }
                    }
                    sparks[i,j].enabled = false;
                }
            }
            flashedMaterials = count;
            successTime = Time.unscaledTime;
            PlayForge("startSound");
            finishPending = true;
        }

        private void AnimateEnhancement()
        {
            if (!EnhancementOpen || !enhancementPage.isActiveAndEnabled) return;
            if (!busy && !Mathf.Approximately(materialWidth, materialList.viewport.rect.width)) ArrangeMaterialList();
            if (!Mathf.Approximately(trayHeight, ingredientTray.viewport.rect.height)) ArrangeIngredientTray();
            float seconds = Time.unscaledTime - enhancementStart;
            for (int i = 0; i < rotatingRunes.Length; i++)
                rotatingRunes[i].localRotation = Quaternion.Euler(0, 0, seconds * RuneDegreesPerSecond[i]);
            float age = Time.unscaledTime - successTime;
            if (awaitingEnhancement) age = Mathf.Min(age, ChargeHold);
            if (finishPending && age >= 1.79f)
            {
                finishPending = false;
                PlayForge("finishSound");
            }
            DrawEnhancementFeedback(Time.unscaledTime - materialAddedAt, age, seconds);
        }

        // 只负责材料和法阵演出。白闪与成功音必须等待服务端确认。
        private void DrawEnhancementFeedback(float addedAge, float successAge, float seconds)
        {
            if (addedAge < .75f && ingredients.Count > 0)
            {
                float opacity = Mathf.Clamp01(1 - (addedAge - .4f) / .35f);
                experienceGain.alpha = opacity;
                // Leave headroom for both the five blue slots and the progress number.
                experienceGain.rectTransform.anchoredPosition = new Vector2(0, 16.5f + 1.5f * Mathf.Clamp01(addedAge / .35f));
                var flash = materialFlashes[ingredients.Count - 1];
                if (addedAge < .24f)
                {
                    flash.rectTransform.localScale = new Vector3(1.96f, 1.25f, 1);
                    flash.color = new Color(.95f, .97f, 1, Mathf.Clamp01(1 - addedAge / .24f));
                }
                else if (experienceGain.text.Length > 0)
                {
                    flash.material = null;
                    flash.sprite = experienceStamp;
                    flash.preserveAspect = true;
                    flash.rectTransform.localScale = Vector3.one;
                    flash.color = new Color(1, 1, 1, opacity);
                }
                else flash.color = Color.clear;
                flashedMaterials = ingredients.Count;
            }
            else if (experienceGain.text.Length > 0) experienceGain.text = string.Empty;
            if (previewFill.enabled) previewFill.color = new Color(1, 1, 1, .76f + .18f * Mathf.Sin(seconds * 6));
            if (successAge < 1.08f)
            {
                var layer = (RectTransform)enhancementPage.transform;
                Vector2 center = layer.InverseTransformPoint(targetFlash.rectTransform.position);
                for (int i = 0; i < flashedMaterials; i++)
                {
                    var flash = materialFlashes[i];
                    if (flash.material != slotLight) continue;
                    float lift = Mathf.InverseLerp(.44f, .82f, successAge);
                    var halo = sparks[i, SparksPerSlot];
                    halo.enabled = true;
                    halo.rectTransform.anchoredPosition = emissionPoints[i];
                    halo.color = Color.Lerp(new Color(.12f, .16f, 1, .68f), new Color(.08f, .43f, 1, .78f),
                        Mathf.InverseLerp(.38f, .50f, successAge)) * (1f - Mathf.InverseLerp(.51f, .83f, successAge));
                    flash.rectTransform.localScale = Vector3.one * (1.02f - lift * .8f);
                    flash.rectTransform.anchoredPosition = Vector2.up * (32 * lift);
                    flash.color = Color.Lerp(new Color(.68f, .69f, 1, 1), new Color(.2f, .9f, 1, 0), lift);
                    for (int j = 0; j < SparksPerSlot; ++j)
                    {
                        var spark = sparks[i,j];
                        float phase = Mathf.InverseLerp(.38f + .04f * j, .94f + .04f * j, successAge);
                        spark.enabled = phase > 0 && phase < 1;
                        if (!spark.enabled) continue;
                        float angle = 2.4f * j + i;
                        float light = Mathf.Sin(Mathf.PI * phase);
                        var spread = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (90 * light);
                        spark.rectTransform.anchoredPosition = Vector2.Lerp(emissionPoints[i], center, phase * phase) + spread;
                        spark.rectTransform.localScale = Vector3.one * (.55f + light);
                        spark.color = new Color(.25f, .92f, 1, light);
                    }
                }
            }
            else if (flashedMaterials > 0 && addedAge >= .75f) ResetFlashes();
            if (successAge >= .61f && successAge <= 1.55f)
            {
                // The recording gathers small cyan motes on the dial before the central white flash.
                var layer = (RectTransform)enhancementPage.transform;
                Vector2 center = layer.InverseTransformPoint(targetFlash.rectTransform.position);
                float phase = Mathf.InverseLerp(.61f, 1.55f, successAge);
                for (int i = 0; i < orbit.Length; ++i)
                {
                    var point = orbit[i];
                    float angle = 2.4f * i - 1.8f * phase;
                    float distance = (152 + 21 * (i % 5)) * (1 - phase * phase);
                    point.rectTransform.anchoredPosition = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                    point.color = new Color(.25f, .89f, 1, Mathf.Sin(Mathf.PI * phase) * (.7f + .3f * Mathf.Sin(i + phase * 12)));
                    point.enabled = true;
                }
            }
            else if (orbit[0] && orbit[0].enabled)
                foreach (var point in orbit) point.enabled = false;
            float Pulse(float center, float width) => Mathf.Clamp01(1 - Mathf.Abs(successAge - center) / width);
            float opening = Pulse(.06f, .48f);
            float charge = Pulse(1.10f, .51f);
            float climax = Pulse(1.60f, .37f);
            // The level is a sibling above the portrait. Cover its old number with the white peak too.
            levelBadge.Set(false, successAge >= 1.42f && successAge < 1.85f ? 0 : enhancementTarget.level, 30);
            float release = Pulse(1.94f, .20f) + .50f * Pulse(2.16f, .63f);
            float surge = Mathf.Max(opening, charge);
            runeGlow.color = new Color(.54f, .78f, 1, Mathf.Max(.56f * Mathf.PingPong(seconds / 4f, 1), Mathf.Max(surge, Mathf.Clamp01(release))));
            successFlash.color = new Color(.35f, .64f, 1f, Mathf.Max(surge, Mathf.Clamp01(release)));
            float radius = Mathf.Lerp(1.10f, .43f, Mathf.InverseLerp(.36f, 1.52f, successAge));
            radius = Mathf.Lerp(radius, 1.14f, Mathf.InverseLerp(1.74f, 2.03f, successAge));
            surgeRing.rectTransform.localScale = Vector3.one * radius;
            var outer = Color.Lerp(new Color(.47f, .58f, 1, opening), new Color(.44f, .42f, 1, opening),
                Mathf.InverseLerp(.13f, .42f, successAge));
            surgeRing.color = Color.Lerp(outer, new Color(.36f, .52f, 1, Mathf.Clamp01(charge * .41f + release)),
                Mathf.InverseLerp(.4f, .8f, successAge));
            targetFlash.rectTransform.localScale = Vector3.one * (.72f + .22f * climax);
            targetFlash.color = Color.Lerp(new Color(.39f, .75f, 1, Mathf.Max(climax, charge * .06f)),
                new Color(.56f, .24f, 1, climax), Mathf.InverseLerp(1.55f, 1.77f, successAge));
        }

        private static readonly float[] RuneDegreesPerSecond = { -11.25f, -22.5f, -33.75f, 11.25f, -22.5f, -22.5f };
    }
}
