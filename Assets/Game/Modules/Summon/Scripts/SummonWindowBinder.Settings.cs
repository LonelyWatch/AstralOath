using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private Sprite mysticMedalIcon;
        private BindingMap moonSlotHeader, medalSlotHeader;
        // 顶栏物品跟随当前池，独立于抽卡报价和图集资源。
        public string SharedHeaderItemId { get; private set; } = nameof(SummonState.mysticMedals);
        public Action<Sprite, int, CancellationToken> StoneGranted { private get; set; }
        private Image stoneRing;
        private GameText stoneCount;
        private readonly Image[] options = new Image[14];

        // 无参数，返回 void。绑定左下角设置与领取按钮，进度环复用预制体已有的白色圆环纹理。
        private void BindSummonUtilities()
        {
            moonSlotHeader = view.Text("moonBalance").GetComponentInParent<BindingMap>(true);
            medalSlotHeader = view.Text("mysticBalance").GetComponentInParent<BindingMap>(true);
            mysticMedalIcon = medalSlotHeader.Require<Image>("icon").sprite;
            var button = view.Button("epic");
            var icon = button.transform.GetChild(0).GetComponent<Image>();
            icon.rectTransform.anchoredPosition = new Vector2(0, 8);
            icon.rectTransform.sizeDelta = Vector2.one * 78;
            var sheet = (Texture2D)view.Panel("moonLight").GetComponentInChildren<RawImage>(true).texture;
            float scale = sheet.width / 192f;
            var ring = Sprite.Create(sheet, new Rect(2 * scale, 0, 98 * scale, 98 * scale), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            stoneRing = GroupImage(button.transform, "StoneProgress", ring, 0, 0, 139, 139);
            stoneRing.type = Image.Type.Filled;
            stoneRing.fillMethod = Image.FillMethod.Radial360;
            stoneRing.fillOrigin = (int)Image.Origin360.Top;
            stoneRing.fillClockwise = false;
            stoneCount = GroupLabel(button.transform, "StoneCount", "", 30, 0, -25, 102, 42);
            stoneCount.fontStyle = FontStyles.Bold;
            screen.Add(() =>
            {
                if (ring) Object.Destroy(ring);
                if (stoneRing) Object.Destroy(stoneRing.gameObject);
                if (stoneCount) Object.Destroy(stoneCount.gameObject);
            });
            Hook("epic", ClaimStone);
            Hook("settings", _ =>
            {
                if (state == null) return Task.CompletedTask;
                if (!options[0]) BuildSettings();
                RenderSummonUtilities(Banner?.id == Covenant && Banner.allowsEpicBookmarks);
                ShowPanel("settingsPanel");
                return Task.CompletedTask;
            });
            Hook("settingsClose", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
        }

        // covenantFunds 表示誓约池可使用史诗书签。返回 void，在切池、领取、改设置和重新登录时刷新服务端状态。
        // covenantFunds 表示是否展示史诗书签，返回 void。同步顶栏身份与图标、金光传承石进度和设置。
        private void RenderSummonUtilities(bool covenantFunds)
        {
            SharedHeaderItemId = covenantFunds ? nameof(SummonState.epicBookmarks) : nameof(SummonState.mysticMedals);
            moonSlotHeader.gameObject.SetActive(!covenantFunds);
            medalSlotHeader.Require<Image>("icon").sprite = covenantFunds ? view.Coin(true) : mysticMedalIcon;
            medalSlotHeader.Require<GameObject>("plus").SetActive(!covenantFunds);
            long count = state == null ? 0 : Math.Max(0, state.drawTotal - state.stoneClaimed * 20);
            stoneRing.fillAmount = Math.Min(count, 20) / 20f;
            stoneRing.color = new Color32(129, 203, 22, 255);
            stoneCount.text = F("stone.progress", count);
            if (!options[0]) return;
            for (int i = 0; i < options.Length; i++)
            {
                bool on = ((state?.autoMask ?? 0) & (1 << (i < 10 ? i : 10 + (i - 10) / 2))) != 0;
                bool selected = i < 10 ? on : on == (i % 2 == 1);
                var image = options[i];
                image.sprite = presentation.groupWhite;
                image.color = selected ? new Color32(245, 245, 246, 255) : new Color(0, 0, 0, .96f);
                if (i >= 10)
                {
                    var label = image.GetComponentInChildren<GameText>();
                    label.fontSharedMaterial = view.Text("settingsTitle").fontSharedMaterial;
                    label.color = selected ? Color.black : new Color32(183, 190, 200, 255);
                }
            }
        }

        // CancellationToken token 随召唤页关闭。返回 Task，一次领取所有达标期次，按回执刷新进度，重放不重复展示。
        private async Task ClaimStone(CancellationToken token)
        {
            if (state == null) return;
            long ordinal = state.stoneClaimed + 1;
            if (ordinal > state.drawTotal / 20)
            {
                notice.Show(F("stone.remaining", ordinal * 20 - state.drawTotal), screen);
                return;
            }
            try
            {
                var result = await api.ClaimStoneAsync(ordinal, token);
                token.ThrowIfCancellationRequested();
                state.goldTransmitStones = result.goldTransmitStones;
                state.drawTotal = result.drawTotal;
                state.stoneClaimed = result.stoneClaimed;
                if (result.granted > 0)
                {
                    var icon = view.Button("epic").transform.GetChild(0).GetComponent<Image>().sprite;
                    StoneGranted?.Invoke(icon, result.granted, token);
                }
            }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested)
            {
                notice.Show(L("status.error"), screen);
            }
        }

        // 无参数，返回 void。首次打开时按三星、四星各两行建立选择按钮，同页重开时复用。
        private void BuildSettings()
        {
            var title = view.Text("settingsTitle");
            var panel = title.transform.parent;
            title.text = L("settings.title");
            var divider = panel.GetChild(title.transform.GetSiblingIndex() + 1).GetComponent<Image>();
            divider.type = Image.Type.Sliced;
            divider.pixelsPerUnitMultiplier = 1f / 1.5f;
            divider.color = new Color32(255, 255, 255, 127);
            view.Text("previewDescription").gameObject.SetActive(false);
            view.Button("previewToggle").gameObject.SetActive(false);
            view.Button("recovery").gameObject.SetActive(false);
            var close = view.Button("settingsClose");
            close.image.color = Color.clear;
            var hint = close.GetComponentInChildren<GameText>(true);
            hint.text = L("settings.close");
            hint.fontSize = hint.fontSizeMax = 26;
            hint.color = new Color32(208, 210, 220, 255);
            var mask = view.Panel("settingsPanel").GetComponent<Image>();
            mask.color = new Color(0, 0, 0, QualitySettings.activeColorSpace == ColorSpace.Linear ? .95f : .78f);
            var dismiss = GroupTap(mask, ClosePanel);
            var content = GroupBox(panel, "Options", 0, 0, 1336, 748);
            // 极细横线在部分分辨率经过九宫格缩放后只剩两端星标，补一条独立像素线。
            GroupImage(content, "Divider", null, 0, 293, 1229, 1.6f).color = new Color(1, 1, 1, .19f);
            string[] elements = { "fire", "ice", "wind", "light", "dark" };
            for (int row = 0; row < 4; row++)
            {
                bool hero = row < 2;
                int stars = 3 + row % 2;
                float y = (hero ? 153 : -162) - row % 2 * 104;
                if (stars == 3)
                {
                    var heading = GroupLabel(content, "Section", L(hero ? "settings.hero" : "settings.artifact"),
                        34, -304, y + 78, 568, 54, TextAlignmentOptions.MidlineLeft);
                    heading.fontStyle = FontStyles.Bold;
                    GroupImage(content, "Star", presentation.groupWhite, -610, y + 78, 17, 17)
                        .rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                }
                var band = GroupImage(content, "Row", presentation.groupWhite, 0, y, 1280, 83);
                band.type = Image.Type.Sliced;
                band.color = new Color(0, 0, 0, .46f);
                GroupLabel(content, "Rule", F(hero ? "settings.transfer" : "settings.sale", stars),
                    28, -435, y, 372, 58, TextAlignmentOptions.MidlineLeft).color = new Color32(219, 225, 235, 255);
                var info = GroupImage(content, "Info", view.Button("info").transform.GetChild(0).GetComponent<Image>().sprite,
                    -233, y, 48, 48);
                info.preserveAspect = true;
                info.color = new Color(1, 1, 1, .56f);
                GroupTap(info, _ =>
                {
                    notice.Show(F(hero ? "settings.hero_hint" : "settings.artifact_hint", stars), screen);
                    return Task.CompletedTask;
                });
                for (int col = 0; col < (hero ? 5 : 2); col++)
                {
                    int index = hero ? row * 5 + col : 10 + (row - 2) * 2 + col;
                    var cell = options[index] = GroupImage(content, "AutoChoice" + index, presentation.groupBlack,
                        hero ? 102 + 120 * col : 191 + 300 * col, y, hero ? 98 : 279, 70);
                    cell.type = Image.Type.Sliced;
                    var edge = cell.gameObject.AddComponent<Outline>();
                    edge.effectDistance = new Vector2(1.5f, -1.5f);
                    edge.effectColor = new Color32(78, 92, 104, 48);
                    if (hero)
                    {
                        var source = heroes.Values.First(h => h.elementId == elements[col]);
                        GroupImage(cell.transform, "Element", source.cardElement ? source.cardElement : source.element, 0, 0, 51, 51).preserveAspect = true;
                    }
                    else GroupLabel(cell.transform, "State", L(col == 0 ? "settings.preview_off" : "settings.preview_on"), 29, 0, 0, 211, 56);
                    GroupTap(cell, token => SetOption(index, token));
                }
            }
            screen.Add(() =>
            {
                if (content) Object.Destroy(content.gameObject);
                if (dismiss) Object.Destroy(dismiss);
            });
        }

        // index 为五属性开关或神器关、开按钮位置，token 绑定窗口生命周期。返回 Task，仅按服务端确认值更新选中态。
        private async Task SetOption(int index, CancellationToken token)
        {
            if (state == null) return;
            int flag = 1 << (index < 10 ? index : 10 + (index - 10) / 2);
            int next = index < 10 ? state.autoMask ^ flag :
                index % 2 == 1 ? state.autoMask | flag : state.autoMask & ~flag;
            if (next == state.autoMask) return;
            try
            {
                int saved = await api.SaveSettingsAsync(next, token);
                token.ThrowIfCancellationRequested();
                state.autoMask = saved;
            }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested)
            {
                notice.Show(L("status.error"), screen);
            }
        }
    }
}
