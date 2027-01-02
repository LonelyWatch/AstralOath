using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    // Owns the ordinary equipment page only. Material use, rolls and rewards remain server-authoritative.
    internal sealed class EquipmentEnhancementBinder
    {
        private const string Prefix = "home.gear.enhance.";
        private readonly EquipmentEnhancement view;
        private readonly BindingScope scope;
        private readonly ILocaleService locale;
        private readonly EquipmentInventoryApi api;
        private readonly Action back;
        private readonly Action<EquipmentInventorySnapshot> changed;
        private readonly Action<EquipmentItemCardBinder, EquipmentInventoryItem> bindCard;
        private readonly Func<EquipmentInventoryItem, string> itemName, gradeName, setLabel;
        private readonly Func<EquipmentStatValue, Sprite> statArt;
        private readonly Func<EquipmentStatValue, string> statValue;
        private readonly Dictionary<string, int> selected = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly UiAudioPlayback.OneShots sounds = new UiAudioPlayback.OneShots();
        private readonly EquipmentItemCardBinder card, thumbnail;
        private readonly NotificationBadgeBinder previewBadge;
        private readonly GameToastBinder notice;
        private readonly RectTransform stone, stoneGlow, inner;
        private readonly RectTransform[] stars = new RectTransform[3];
        private readonly Image glow, success, cardFlash, lightning;
        private readonly Image[] flashes = new Image[5];
        private readonly RawImage[] sweeps = new RawImage[5];
        private readonly Image[,] sparks = new Image[5, 6];
        private readonly GameText gain;
        private readonly Image experienceFill;
        private const float ChargeHold = 1.6f;
        private int consumed;
        private long previewXp;
        private float detailWidth;
        private float previewStart;
        private EquipmentInventorySnapshot inventory;
        private EquipmentInventorySnapshot presentedReceipt;
        private EquipmentInventoryItem target;
        private EquipmentEnhancementRules rules;
        private EquipmentEnhancementProfile profile;
        private EquipmentEnhancementMaterialRule[] materials = Array.Empty<EquipmentEnhancementMaterialRule>();
        private EquipmentEnhancementResult lastResult;
        private EquipmentEnhancementMaterial[] retryMaterials;
        private string requestId, quantityKind;
        private long requestVersion;
        private int quantityLimit, autoLevel = 3;
        private readonly QuantitySelectBinder quantityControl;
        private bool powderOnly, submitting, animating, startPlayed, finishPlayed;
        private float animationStart, idleStart;
        private float resultSweepStart = -1;
        private readonly bool[] resultSweepRows = new bool[4];
        private bool resultSweepScore;
        private EquipmentEnhancementResultDisplay resultDisplay;
        private string message;
        private T Get<T>(string key) where T : UnityEngine.Object => view.Map.Require<T>(key);
        private string L(string key) => locale.Resolve(Prefix + key);
        private string F(string key, params object[] values) => GameText.Format(locale, Prefix + key, values);
        private static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
        private readonly UIPanelBase.Panels panels;
        private bool Closed => scope.Token.IsCancellationRequested;
        private bool Editable => !Closed && !submitting && !animating && retryMaterials == null && Supported && target.enhanceLevel < 15;
        private bool Supported => target != null && target.enhancementSupported && profile != null && profile.supported;

        internal EquipmentEnhancementBinder(EquipmentEnhancement view, BindingScope scope, ILocaleService locale,
            EquipmentInventoryApi api, Action back, Action<EquipmentInventorySnapshot> changed,
            Action<EquipmentItemCardBinder, EquipmentInventoryItem> bindCard, Func<EquipmentInventoryItem, string> itemName,
            Func<EquipmentStatValue, Sprite> statArt, Func<EquipmentStatValue, string> statValue,
            Func<EquipmentInventoryItem, string> gradeName, Func<EquipmentInventoryItem, string> setLabel)
        {
            this.view = view; this.scope = scope; this.locale = locale; this.api = api;
            view.AlignIngredientCounts();
            panels = new UIPanelBase.Panels(scope.Token);
            this.back = back; this.changed = changed; this.bindCard = bindCard; this.itemName = itemName;
            this.statArt = statArt; this.statValue = statValue; this.gradeName = gradeName; this.setLabel = setLabel;
            card = new EquipmentItemCardBinder(Get<BindingMap>("card"));
            thumbnail = new EquipmentItemCardBinder(Get<BindingMap>("thumbnail"));
            previewBadge = new NotificationBadgeBinder(Get<BindingMap>("previewBadge"));
            notice = new GameToastBinder(GameToast.ForInstance(Get<GameObject>("successToast")));
            gain = Get<GameText>("gain");
            experienceFill = Get<RectTransform>("fill").GetComponent<Image>();
            stone = Get<RectTransform>("stone");
            stoneGlow = Get<RectTransform>("stone_glow");
            inner = Get<RectTransform>("panta_in");
            glow = Get<Image>("glow");
            success = Get<Image>("success");
            cardFlash = Get<Image>("CardFlash");
            lightning = Get<Image>("Lightning");
            for (int i = 0; i < stars.Length; i++) stars[i] = Get<RectTransform>("star_0" + (i + 1));
            for (int i = 0; i < flashes.Length; i++)
            {
                flashes[i] = Get<Image>("ingredientFlash" + i);
                var burst = Get<BindingMap>("burst" + i);
                for (int j = 0; j < sparks.GetLength(1); j++) sparks[i, j] = burst.Require<Image>("spark" + j);
                sweeps[i] = Get<RawImage>(i < 4 ? "subSweep" + i : "scoreSweep");
                Get<GameButton>("remove" + i).KeepBrightnessWhenDisabled = true;
            }
            // Both cards display the same read-only equipment. Their art should stay fully lit.
            card.Select.KeepBrightnessWhenDisabled = thumbnail.Select.KeepBrightnessWhenDisabled = true;
            void Hook(string key, UnityAction action)
            {
                var control = Get<GameButton>(key);
                control.onClick.AddListener(action);
                scope.Add(() => { if (control) control.onClick.RemoveListener(action); });
            }
            Get<GameButton>("back").FeedbackSound = GameUiFeedback.Sound.PageBack;
            Hook("back", () =>
            {
                if (panels.IsOpen(Get<GameObject>("quantityPopup"))) _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false);
                else if (panels.IsOpen(Get<GameObject>("autoPopup"))) _ = panels.SetVisibleAsync(Get<GameObject>("autoPopup"), false);
                else back();
            });
            Hook("submit", () => { if (!submitting && !animating) _ = SubmitAsync(); });
            Hook("clear", () => { if (Editable) { selected.Clear(); lastResult = null; Play("slotOutSound"); Refresh(); } });
            Hook("auto", () => { if (Editable) { RefreshAutoLabels(); _ = panels.SetVisibleAsync(Get<GameObject>("autoPopup"), !panels.IsOpen(Get<GameObject>("autoPopup"))); } });
            Hook("powderOnly", () => { powderOnly = !powderOnly; RefreshAutoLabels(); });
            for (int i = 0; i < 5; i++)
            {
                int stage = 3 + i * 3;
                Hook("auto" + stage, () => AutoRegister(stage));
                int index = i;
                Hook("remove" + i, () =>
                {
                    if (!Editable) return;
                    var sorted = SelectedRules();
                    if (index >= sorted.Length) return;
                    selected.Remove(sorted[index].id); lastResult = null; Play("slotOutSound"); Refresh();
                });
            }
            for (int i = 0; i < 4; i++)
            {
                int row = i;
                var button = Get<BindingMap>("row" + i).Require<GameButton>("select");
                UnityAction handler = () => { if (Editable && row < materials.Length) OpenQuantity(materials[row]); };
                button.onClick.AddListener(handler); scope.Add(() => { if (button) button.onClick.RemoveListener(handler); });
            }
            Hook("quantityCancel", () => panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false));
            quantityControl = new QuantitySelectBinder(new QuantitySelect(Get<BindingMap>("quantity")), locale, scope, null);
            Hook("quantityConfirm", () =>
            {
                if (!Editable || quantityKind == null) return;
                selected[quantityKind] = quantityControl.Value;
                lastResult = null; _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false); Play("slotInSound"); Refresh();
            });
            Canvas.willRenderCanvases += Animate;
            scope.Add(() =>
            {
                Canvas.willRenderCanvases -= Animate; sounds.FadeOut();
                _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false); _ = panels.SetVisibleAsync(Get<GameObject>("autoPopup"), false);
                resultSweepStart = -1; UpdateResultSweeps();
                selected.Clear(); target = null; inventory = null;
            });
            BindLabels();
        }

        // 准备强化规则，inventory 为 EquipmentInventorySnapshot 库存，target 为 EquipmentInventoryItem 目标，token 为 CancellationToken 窗口生命周期，返回 Task 至可预览。
        internal async Task ShowAsync(EquipmentInventorySnapshot inventory, EquipmentInventoryItem target, CancellationToken token)
        {
            this.inventory = inventory; this.target = target; idleStart = Time.unscaledTime;
            resultDisplay = new EquipmentEnhancementResultDisplay(target);
            resultSweepStart = -1;
            UpdateResultSweeps();
            message = null; Refresh();
            rules = await api.FetchEnhancementRulesAsync(token);
            token.ThrowIfCancellationRequested();
            profile = rules.profiles.FirstOrDefault(row => row.itemLevel == target.itemLevel && row.grade == target.grade &&
                row.slot == target.slot && row.mainKind == target.mainStat.kind);
            string group = target.slot == "ring" || target.slot == "necklace" ? "j" : "e";
            var standard = new[] { "ma_est1" + group, "ma_est2" + group, "ma_est4" + group, "ma_est6" + group };
            materials = standard.Select(id => rules.materials.FirstOrDefault(row => row.id == id && row.slots.Contains(target.slot)))
                .Where(row => row != null).ToArray();
            message = !Supported ? L("unsupported") : target.enhanceLevel == 15 ? L("maximum") : null;
            var pending = api.GetPendingEnhancement(target.instanceId);
            if (pending != null)
            {
                retryMaterials = pending.materials; requestId = pending.requestId; requestVersion = pending.expectedVersion;
                foreach (var material in retryMaterials) selected[material.kind] = material.quantity;
                message = L("retry");
            }
            Refresh();
        }

        internal async Task RefreshExternalAsync(EquipmentInventorySnapshot incoming, CancellationToken token)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, scope.Token);
            linked.CancelAfter(TimeSpan.FromSeconds(15));
            while (submitting || animating) await Task.Delay(50, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            // A readback cannot rewrite an already dispatched recipe or its original expected version.
            if (retryMaterials != null || target == null || incoming == null || inventory != null && incoming.version < inventory.version) return;
            var fresh = incoming.items.FirstOrDefault(item => item.instanceId == target.instanceId);
            if (fresh == null) { back(); return; }
            bool targetChanged = JsonUtility.ToJson(target) != JsonUtility.ToJson(fresh);
            inventory = incoming;
            target = fresh;
            if (targetChanged)
            {
                selected.Clear();
                requestId = null;
                lastResult = null;
                resultDisplay = new EquipmentEnhancementResultDisplay(target);
                resultSweepStart = -1;
                UpdateResultSweeps();
                if (rules != null)
                    profile = rules.profiles.FirstOrDefault(row => row.itemLevel == target.itemLevel && row.grade == target.grade &&
                        row.slot == target.slot && row.mainKind == target.mainStat.kind);
                _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false);
                message = L("conflict");
            }
            else
            {
                foreach (string kind in selected.Keys.ToArray())
                {
                    int available = (int)Math.Min(int.MaxValue, Math.Max(0, Balance(kind)));
                    if (available == 0) selected.Remove(kind);
                    else selected[kind] = Math.Min(selected[kind], available);
                }
                if (panels.IsOpen(Get<GameObject>("quantityPopup")))
                {
                    int quantity = quantityControl.Value;
                    var material = materials.FirstOrDefault(row => row.id == quantityKind);
                    _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false);
                    if (material != null)
                    {
                        OpenQuantity(material);
                        quantityControl.SetRange(1, Math.Max(1, quantityLimit), quantity);
                    }
                }
            }
            Refresh();
        }

        private void BindLabels()
        {
            Get<GameText>("quantityDismiss").text = locale.Resolve("home.growth.close");
            foreach (var key in new[] { "title", "materialsTitle", "scoreLabel", "overflow", "arcaneLabel", "quantityTitle", "quantityInstruction" })
                Get<GameText>(key).text = L(key);
            foreach (var key in new[] { "submit", "clear", "auto", "quantityConfirm" })
                Get<GameText>(key + "Label").text = L(key);
            RefreshAutoLabels();
        }

        private void RefreshAutoLabels()
        {
            // The source uses separate checkbox images; do not render the old text-square prefix.
            Get<GameText>("powderOnlyLabel").text = L("powderOnly").TrimStart('□', '☑', ' ');
            Get<Image>("powderOnlyCheck").enabled = powderOnly;
            for (int stage = 3; stage <= 15; stage += 3)
            {
                Get<GameText>("auto" + stage + "Label").text = F("stage", stage);
                Get<GameText>("auto" + stage + "Label").fontStyle = stage == autoLevel ? TMPro.FontStyles.Bold : TMPro.FontStyles.Normal;
                Get<GameText>("auto" + stage + "Label").color = stage == autoLevel ? Color.white : new Color32(191, 191, 191, 255);
                Get<Image>("auto" + stage + "Selected").enabled = stage == autoLevel;
            }
        }

        private void OpenQuantity(EquipmentEnhancementMaterialRule material)
        {
            long otherXp = SelectionExperience() - (long)material.experience * Quantity(material.id);
            long remaining = Math.Max(0, profile.xpThresholds[15] - target.xp - otherXp);
            quantityLimit = (int)Math.Min(int.MaxValue, Math.Min(Balance(material.id), (remaining + material.experience - 1) / material.experience));
            if (quantityLimit < 1) { message = L("noMaterials"); Refresh(); return; }
            quantityKind = material.id;
            quantityControl.SetRange(1, quantityLimit, Quantity(material.id));
            _ = panels.SetVisibleAsync(Get<GameObject>("autoPopup"), false); _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), true);
        }

        private void AutoRegister(int stage)
        {
            if (!Editable) return;
            stage = Math.Max(stage, Math.Min(15, (target.enhanceLevel / 3 + 1) * 3)); autoLevel = stage;
            long needed = Math.Max(0, profile.xpThresholds[stage] - target.xp);
            selected.Clear();
            var ordered = materials.Where(row => !powderOnly || row.experience == materials.Min(m => m.experience))
                .OrderByDescending(row => row.experience).ToArray();
            foreach (var material in ordered)
            {
                if (needed <= 0) break;
                long available = Balance(material.id);
                long count = Math.Min(available, needed / material.experience);
                if (count > 0) { selected[material.id] = (int)Math.Min(count, int.MaxValue); needed -= count * material.experience; }
            }
            if (needed > 0)
            {
                var extra = ordered.OrderBy(row => row.experience).FirstOrDefault(row => Balance(row.id) > Quantity(row.id));
                if (extra != null) { selected[extra.id] = Quantity(extra.id) + 1; needed = 0; }
            }
            lastResult = null; message = needed > 0 ? L("noMaterials") : null;
            _ = panels.SetVisibleAsync(Get<GameObject>("autoPopup"), false); Play("slotInSound"); Refresh();
        }

        private int Quantity(string kind) => selected.TryGetValue(kind, out var count) ? count : 0;
        private long Balance(string kind) => inventory?.materials?.items?.FirstOrDefault(row => row.kind == kind)?.quantity ?? 0;
        private long SelectionExperience() => materials.Sum(row => (long)Quantity(row.id) * row.experience);
        private long Cost() => materials.Sum(row => (long)Quantity(row.id) * row.goldPerUnit);
        private EquipmentEnhancementMaterialRule[] SelectedRules() => materials.Where(row => Quantity(row.id) > 0).OrderByDescending(row => row.experience).ToArray();
        private int PreviewLevel(long xp)
        {
            if (profile == null) return target?.enhanceLevel ?? 0;
            int level = target.enhanceLevel;
            while (level < 15 && xp >= profile.xpThresholds[level + 1]) level++;
            return level;
        }

        /// <summary>在装备变化或列宽重排后适配名称、属性和材料。next（int）为预期强化等级。无返回值。</summary>
        private void RefreshDetails(int next)
        {
            detailWidth = Get<GameText>("mainValue").rectTransform.rect.width;
            view.ShowDetail("grade", gradeName(target));
            view.ShowDetail("name", itemName(target));
            Get<GameText>("grade").color = target.grade switch
            {
                "epic" => new Color32(232, 66, 37, 255), "heroic" => new Color32(187, 91, 205, 255),
                "rare" => new Color32(91, 163, 221, 255), "good" => new Color32(126, 176, 64, 255),
                _ => new Color32(181, 181, 181, 255)
            };
            Get<GameText>("set").text = setLabel(target);
            var setIcon = Get<Image>("setIcon");
            setIcon.sprite = Get<BindingMap>("thumbnail").Require<Image>("setIcon").sprite;
            setIcon.enabled = setIcon.sprite;
            var icon = Get<Image>("mainIcon"); icon.sprite = statArt(target.mainStat); icon.enabled = icon.sprite;
            int scoreDelta = resultDisplay?.ScoreDelta(target) ?? 0;
            view.ShowDetail("mainName", StatName(target.mainStat.kind));
            view.ShowDetail("mainValue", statValue(target.mainStat));
            view.ShowDetail("mainGain", Supported && next > target.enhanceLevel
                ? F("increase", statValue(new EquipmentStatValue { kind = target.mainStat.kind, value = profile.mainValues[next] - target.mainStat.value })) : "", 18f);
            for (int i = 0; i < 4; i++)
            {
                var stat = i < target.substats.Length ? target.substats[i] : null;
                int delta = stat == null ? 0 : resultDisplay?.SubstatDelta(stat) ?? 0;
                var name = view.ShowDetail("subName" + i, stat == null ? "" : StatName(stat.kind) + EquipmentEnhancementResultDisplay.CountSuffix(stat));
                var value = view.ShowDetail("subValue" + i, stat == null ? "" : statValue(stat) + (delta <= 0 ? "" : " <color=#FF7E00>" +
                    F("delta", statValue(new EquipmentStatValue { kind = stat.kind, value = delta })) + "</color>"), scoreDelta <= 0 || delta > 0 ? 18f : 101f);
                name.color = delta > 0 ? Color.white : new Color32(119, 120, 132, 255);
                value.color = delta > 0 ? Color.white : new Color32(171, 179, 191, 255);
            }
            string group = target.slot == "ring" || target.slot == "necklace" ? "accessory" : "equipment";
            for (int i = 0; i < 4 && i < materials.Length; i++)
            {
                var row = Get<BindingMap>("row" + i);
                view.ShowDetail("name", L(group + "Material" + i), row: row);
                view.ShowDetail("experience", Number(materials[i].experience), row: row);
            }
            view.ShowDetail("score", Number(EquipmentScoreCalculator.Calculate(target.ToPiece())) +
                (scoreDelta <= 0 ? "" : "<color=#FF7E00>" + F("delta", Number(scoreDelta)) + "</color>"), scoreDelta > 0 ? 40f : 18f);
        }

        /// <summary>刷新强化预览或已结算的装备属性、材料与余额。无参数，无返回值。</summary>
        private void Refresh()
        {
            if (Closed || target == null) return;
            bindCard(card, target); bindCard(thumbnail, target);
            long exp = SelectionExperience(); int next = PreviewLevel(target.xp + exp);
            RefreshDetails(next);
            // During the forge animation the new wallet is already authoritative. Keep the
            // previous attributes and recipe price until the result cue, without a second deduction.
            var wallet = presentedReceipt ?? inventory;
            Get<GameText>("balance").text = Number(wallet.materials?.gold ?? 0);
            Get<GameText>("cost").text = Number(Cost());
            if (exp != previewXp)
            {
                previewXp = exp;
                previewStart = Time.unscaledTime;
                gain.alpha = 1;
            }
            gain.text = exp == 0 || animating ? "" : F("experienceGain", Number(exp));
            previewBadge.Set(false, next > target.enhanceLevel ? next : 0);
            long start = Supported ? profile.xpThresholds[target.enhanceLevel] : 0;
            long required = Supported && target.enhanceLevel < 15 ? profile.xpThresholds[target.enhanceLevel + 1] - start : 0;
            Get<GameText>("experience").text = target.enhanceLevel == 15 ? L("maxExperience") : F("experience", Number(target.xp + exp - start), Number(required));
            var fill = experienceFill.rectTransform;
            experienceFill.color = exp > 0 ? new Color32(183, 191, 206, 204) : new Color32(174, 139, 74, 255);
            fill.localScale = new Vector3(required == 0 ? 1 : Mathf.Clamp01((float)(target.xp + exp - start) / required), 1, 1);
            Get<GameText>("status").text = message ?? "";
            var selectedRules = SelectedRules();
            for (int i = 0; i < 5; i++)
            {
                var material = i < selectedRules.Length && (!animating || i >= consumed) ? selectedRules[i] : null;
                var image = Get<Image>("ingredient" + i); image.sprite = material == null ? null : MaterialIcon(material); image.enabled = image.sprite;
                var quality = Get<Image>("ingredientQuality" + i);
                quality.sprite = material == null ? null : Get<Image>("materialQuality" + Array.FindIndex(materials,row=>row.id==material.id)).sprite;
                quality.enabled = quality.sprite;
                Get<GameText>("ingredientCount" + i).text = material == null ? "" : Number(Quantity(material.id));
                Get<GameButton>("remove" + i).interactable = Editable && material != null;
            }
            for (int i = 0; i < 4; i++)
            {
                var map = Get<BindingMap>("row" + i); var row = i < materials.Length ? materials[i] : null;
                map.gameObject.SetActive(row != null); if (row == null) continue;
                map.Require<Image>("icon").sprite = MaterialIcon(row);
                map.Require<GameText>("quantityLabel").text = L("quantityLabel");
                int reserved = presentedReceipt != null ? 0 : Quantity(row.id);
                long stock = wallet.materials?.items?.FirstOrDefault(item => item.kind == row.id)?.quantity ?? 0;
                map.Require<GameText>("quantity").text = reserved == 0 ? Number(stock) : F("selectedQuantity", Number(stock - reserved), reserved);
                map.Require<GameText>("quantity").color = reserved > 0 ? new Color32(112, 172, 42, 255) : Color.white;
                var select = map.Require<GameButton>("select");
                select.KeepBrightnessWhenDisabled = animating && stock > 0;
                select.interactable = Editable && stock > 0;
            }
            Get<GameButton>("clear").KeepBrightnessWhenDisabled = Editable || animating;
            Get<GameButton>("submit").KeepBrightnessWhenDisabled = Editable && exp == 0 || animating;
            Get<GameButton>("auto").KeepBrightnessWhenDisabled = animating;
            Get<GameButton>("submit").interactable = !submitting && !animating && (retryMaterials != null || (Editable && exp > 0 && Cost() <= (inventory.materials?.gold ?? 0)));
            Get<GameButton>("clear").interactable = Editable && selected.Count > 0;
            Get<GameButton>("auto").interactable = Editable;
        }

        private Sprite MaterialIcon(EquipmentEnhancementMaterialRule material)
        {
            int index = Array.FindIndex(materials, row => row.id == material.id);
            string group = target.slot == "ring" || target.slot == "necklace" ? "acce" : "equip";
            return Get<Image>("materialArt_" + group + "_" + Mathf.Max(0, index)).sprite;
        }

        private string StatName(string kind)
        {
            return locale.Resolve("home.gear." + kind);
        }

        private async Task SubmitAsync()
        {
            if ((!Editable && retryMaterials == null) || submitting || animating || target == null) return;
            var inputs = retryMaterials ?? SelectedRules().Select(row => new EquipmentEnhancementMaterial { kind = row.id, quantity = Quantity(row.id) }).ToArray();
            if (inputs.Length == 0) return;
            if (requestId == null) { requestId = Guid.NewGuid().ToString("N"); requestVersion = inventory.version; }
            retryMaterials = inputs; submitting = true; message = null;
            try
            {
                // 先播放投料。回执到达前只显示预留，保持选材和原始库存可恢复。
                presentedReceipt = null; lastResult = null; resultSweepStart = -1;
                animating = true; consumed = 0; animationStart = Time.unscaledTime; startPlayed = finishPlayed = false;
                _ = panels.SetVisibleAsync(Get<GameObject>("autoPopup"), false);
                _ = panels.SetVisibleAsync(Get<GameObject>("quantityPopup"), false);
                Refresh();
                var receipt = await api.EnhanceAsync(target.instanceId, requestId, inputs, requestVersion, scope.Token);
                if (Closed) return;
                // The receipt is already authoritative. The visual clock only delays the presentation of its snapshot.
                presentedReceipt = receipt.inventory;
                lastResult = receipt.result;
                changed(receipt.inventory);
                retryMaterials = null; requestId = null; message = null;
                animationStart = Mathf.Max(animationStart, Time.unscaledTime - ChargeHold);
                Refresh();
            }
            catch (OperationCanceledException) when (Closed) { }
            catch (EquipmentRequestException error)
            {
                if (Closed) return;
                if (error.Status == HttpStatusCode.Conflict)
                {
                    try
                    {
                        inventory = await api.FetchAsync(scope.Token);
                        if (Closed) return;
                        target = inventory.items.FirstOrDefault(row => row.instanceId == target.instanceId);
                        changed(inventory); selected.Clear(); retryMaterials = null; requestId = null;
                        message = L("conflict");
                    }
                    catch (OperationCanceledException) when (Closed) { }
                    catch (Exception) { if (!Closed) message = L("retry"); }
                }
                else if ((int)error.Status < 500 && error.Status != HttpStatusCode.RequestTimeout)
                { retryMaterials = null; requestId = null; message = L("rejected"); }
                else message = L("retry");
            }
            catch (Exception error)
            {
                if (!Closed) { message = L("retry"); Debug.LogWarning("Equipment enhancement awaiting receipt: " + error.GetType().Name); }
            }
            finally
            {
                submitting = false;
                if (presentedReceipt == null) { animating = false; consumed = 0; }
                if (!Closed) Refresh();
            }
        }

        private void Play(string key) => sounds.Play(Get<AudioSource>("audio"), Get<AudioSource>(key).clip);
        /// <summary>更新强化动画和窗口尺寸变化后的属性列宽。无参数，无返回值。</summary>
        private void Animate()
        {
            if (Closed || !view.Root.activeInHierarchy) return;
            if (target != null && !Mathf.Approximately(detailWidth, Get<GameText>("mainValue").rectTransform.rect.width))
                RefreshDetails(PreviewLevel(target.xp + SelectionExperience()));
            float idle = Time.unscaledTime - idleStart;
            float elapsed = animating ? Time.unscaledTime - animationStart : -1;
            if (animating && presentedReceipt == null) elapsed = Mathf.Min(elapsed, ChargeHold);
            if (animating && elapsed >= .48f && !startPlayed) { startPlayed = true; Play("startSound"); }
            if (animating && elapsed >= 2.21f && !finishPlayed)
            {
                finishPlayed = true; Play("finishSound");
                if (lastResult?.successTier == "good") Play("goodSound");
                else if (lastResult?.successTier == "great") Play("greatSound");
            }
            UpdateDial(idle, elapsed);
            if (animating && elapsed >= 2.25f)
            {
                inventory = presentedReceipt;
                int previousScore = EquipmentScoreCalculator.Calculate(target.ToPiece());
                target = inventory.items.First(row => row.instanceId == target.instanceId);
                for (int i = 0; i < resultSweepRows.Length; i++)
                    resultSweepRows[i] = i < target.substats.Length && lastResult.changes != null &&
                        lastResult.changes.Any(row => row.kind == target.substats[i].kind && row.after != row.before);
                resultSweepScore = previousScore != EquipmentScoreCalculator.Calculate(target.ToPiece());
                resultSweepStart = Time.unscaledTime;
                presentedReceipt = null;
                animating = false;
                selected.Clear();
                message = target.enhanceLevel == 15 ? L("maximum") : null;
                Refresh();
                if (Application.isPlaying)
                    notice.Show(lastResult.returnedPowderQuantity > 0
                        ? F("successWithRefund", Number(lastResult.returnedPowderQuantity)) : L("success"), scope);
            }
            UpdateResultSweeps();
        }

        private void UpdateResultSweeps()
        {
            // Source animation:32 samples at30fps, 1.0333s. It is a visual tail only.
            float elapsed = resultSweepStart < 0 ? -1 : Time.unscaledTime - resultSweepStart;
            bool active = elapsed >= 0 && elapsed < 1.0333f;
            int frame = active ? Mathf.Min(31, Mathf.FloorToInt(elapsed * 30)) : 0;
            var uv = new Rect(frame % 8 / 8f, 1 - (frame / 8 + 1) / 4f, 1f / 8, 1f / 4);
            for (int i = 0; i < 5; i++)
            {
                var image = sweeps[i];
                image.enabled = active && (i < 4 ? resultSweepRows[i] : resultSweepScore);
                if (image.enabled) image.uvRect = uv;
            }
        }

        private void UpdateBurst(int index, float elapsed)
        {
            float age = elapsed - .36f - .1f * index;
            bool active = animating && index < selected.Count && age >= 0 && age < .95f;
            var flash = flashes[index];
            if (!active && !flash.enabled) return;
            flash.enabled = active;
            if (active)
                flash.color = new Color(.35f, .37f, 1, Mathf.Exp(-Mathf.Pow((age - .31f) / .31f, 2)));
            // Reuse the six authored glints per cell. A staggered fan reproduces the short blue
            // spray without allocating particle systems or starting coroutines on a closed page.
            for (int j = 0; j < sparks.GetLength(1); j++)
            {
                var spark = sparks[index, j];
                float phase = (age - (j % 3) * .062f) / .8f;
                spark.enabled = active && phase > 0 && phase < 1;
                if (!spark.enabled) continue;
                float angle = (index * 1.4f + j * 2.4f);
                float distance = (70 + j * 8) * (1 - Mathf.Pow(1 - phase, 3));
                float brightness = Mathf.Sin(phase * Mathf.PI);
                spark.color = new Color(.15f, .93f, 1, brightness);
                spark.rectTransform.localScale = Vector3.one * (.45f + brightness * .55f);
                spark.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle) * distance,
                    Mathf.Sin(angle) * distance + 125 * phase * phase);
            }
        }

        // itemupgrade_main_v2. The stone and its luminous glyphs are attached to the same
        // 16-second clockwise turn, while the inner seal runs counter-clockwise over 32 seconds.
        private void UpdateDial(float idle, float elapsed)
        {
            float tail = resultSweepStart < 0 ? -1 : Time.unscaledTime - resultSweepStart;
            float time = animating ? elapsed : tail >= 0 && tail < 1.1f ? 2.25f + tail : -1;
            float pulse = time < 0 ? 0 : Mathf.InverseLerp(1.83f, 1.94f, time) * Mathf.InverseLerp(2.23f, 1.94f, time);
            stone.localEulerAngles = stoneGlow.localEulerAngles = Vector3.back * (idle * 22.5f);
            stone.localScale = stoneGlow.localScale = Vector3.one * (1 - .07f * pulse);
            inner.localEulerAngles = Vector3.forward * (idle * 11.25f);
            for (int i = 0; i < stars.Length; i++)
                stars[i].localEulerAngles = Vector3.back * (idle * (8 + i));
            float charge = time < 0 ? 0 : Mathf.InverseLerp(1.06f, 1.43f, time) * Mathf.InverseLerp(2.30f, 1.95f, time);
            float release = time < 0 ? 0 : Mathf.InverseLerp(1.90f, 1.97f, time) * Mathf.InverseLerp(3.35f, 2.33f, time);
            glow.color = new Color(.59f, .79f, 1, Mathf.Max(.95f * Mathf.PingPong(idle * .25f, 1), Mathf.Max(charge, release)));
            var tint = Color.Lerp(new Color(.91f, .96f, 1), new Color(.75f, .51f, 1), Mathf.InverseLerp(1.45f, 1.92f, time));
            cardFlash.color = new Color(tint.r, tint.g, tint.b, charge);
            success.color = Color.Lerp(new Color(tint.r, tint.g, tint.b, charge), new Color(0, .65f, 1, release), release);
            success.rectTransform.localScale = Vector3.one * (1 + pulse * .49f);
            lightning.color = new Color(.51f, .73f, 1, .7f * Mathf.Max(charge, release));
            lightning.rectTransform.localScale = Vector3.one * (1 + .45f * pulse);
            if (previewXp > 0)
            {
                float previewTime = Time.unscaledTime - previewStart;
                gain.alpha = Mathf.InverseLerp(1.7f, .96f, previewTime);
                var color = experienceFill.color;
                color.a = .49f + .39f * Mathf.Sin(previewTime * (2 * Mathf.PI / 1.35f));
                experienceFill.color = color;
            }
            for (int i = 0; i < flashes.Length; i++) UpdateBurst(i, elapsed);
            while (animating && consumed < selected.Count && elapsed >= .38f + .10f * consumed)
            {
                // This affects only the visual strip. The server owns the debit and the target roll.
                Get<Image>("ingredient" + consumed).enabled = false;
                Get<Image>("ingredientQuality" + consumed).enabled = false;
                Get<GameText>("ingredientCount" + consumed).text = "";
                consumed++;
            }
        }
    }

    // Each newly opened page owns this baseline; consecutive authoritative replies do not replace it.
    internal sealed class EquipmentEnhancementResultDisplay
    {
        private readonly Dictionary<string, int> openingSubstats = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly int openingScore;

        internal EquipmentEnhancementResultDisplay(EquipmentInventoryItem opening)
        {
            openingScore = EquipmentScoreCalculator.Calculate(opening.ToPiece());
            foreach (var stat in opening.substats) openingSubstats[stat.kind] = stat.value;
        }

        public int SubstatDelta(EquipmentStatValue stat) => stat.value -
            (openingSubstats.TryGetValue(stat.kind, out var initial) ? initial : 0);
        public int ScoreDelta(EquipmentInventoryItem item) => EquipmentScoreCalculator.Calculate(item.ToPiece()) - openingScore;
        public static string CountSuffix(EquipmentStatValue stat) => stat.enhancementCountKnown && stat.enhancementCount > 0
            ? " <color=#FF7E00>(" + stat.enhancementCount.ToString(CultureInfo.InvariantCulture) + ")</color>" : "";
    }
}
