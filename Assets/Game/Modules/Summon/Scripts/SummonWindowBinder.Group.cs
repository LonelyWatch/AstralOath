using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private GameObject groupLayer;
        private BindingScope groupScope;
        private Action groupBack;
        private string groupRevision;
        private bool groupClosing;
        private Material groupInk;
        private HeroArtImages groupIcons;
        private readonly Dictionary<string, string> exchanges = new();

        // 判定左侧活动入口。SummonBanner item 是一个报价。返回 bool，组合池在选人前也有独立入口。
        private static bool IsPickupTab(SummonBanner item) => item.group != null || !string.IsNullOrEmpty(item.featuredHero);

        // 限定首抽、重抽和确认共用的可抽条件。SummonBanner banner 是当前报价。返回 bool，未选满或仅兑换时为假。
        private static bool GroupReady(SummonBanner banner) =>
            banner != null && (banner.group == null || !banner.group.shopOnly && banner.group.heroIds?.Length == 3);

        // 创建以中心为原点的组合页节点。Transform parent 为容器，string name 为节点名，float x、y、width、height 为中心和尺寸。
        // 返回 RectTransform，所有子节点按 720 高度的设计坐标布局。
        private static RectTransform GroupBox(Transform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
            return rect;
        }

        // 绘制底板或图标。Transform parent 是父级，string name 是节点名，Sprite sprite 为空时使用纯色。
        // float x、y、width、height 表示中心和尺寸，返回 Image，默认不拦截点击。
        private static Image GroupImage(Transform parent, string name, Sprite sprite, float x, float y, float width, float height)
        {
            var image = GroupBox(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        // 绘制本地化标题或说明。Transform parent 为容器，string name、value 为节点名和文案，int size 为字号，
        // float x、y、width、height 为中心和尺寸，TextAlignmentOptions alignment 指定对齐方式。返回 GameText，整页共享描边。
        private GameText GroupLabel(Transform parent, string name, string value, int size, float x, float y,
            float width, float height, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            var source = view.Text("pity");
            if (!groupInk)
            {
                groupInk = new Material(source.fontSharedMaterial);
                groupInk.EnableKeyword("OUTLINE_ON");
                groupInk.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(7, 11, 23, 255));
                groupInk.SetFloat(ShaderUtilities.ID_OutlineWidth, .21f);
                groupInk.SetFloat(ShaderUtilities.ID_FaceDilate, .13f);
            }
            var text = GroupBox(parent, name, x, y, width, height).gameObject.AddComponent<GameText>();
            text.font = source.font;
            text.fontSharedMaterial = groupInk;
            text.enableWordWrapping = false;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.fontSize = text.fontSizeMax = size;
            text.fontSizeMin = size * .65f;
            text.enableAutoSizing = true;
            text.text = value;
            return text;
        }

        // 生成组合召唤操作按钮。Transform parent 是父级，string name、label 为节点名和文字，bool green 选绿色主按钮，
        // float x、y、width、height 为中心和大小，Func<CancellationToken,Task> action 为可取消操作。返回 GameButton。
        private GameButton GroupButton(Transform parent, string name, string label, bool green, float x, float y,
            float width, float height, Func<CancellationToken, Task> action)
        {
            var bg = GroupImage(parent, name, green ? presentation.groupGreen : presentation.groupBlue, x,y,width,height);
            bg.type = Image.Type.Sliced;
            var button = GroupTap(bg, action);
            if (!string.IsNullOrEmpty(label))
                GroupLabel(bg.transform, "Caption", label, Mathf.Min(25, Mathf.RoundToInt(height*.4f)),0,1,width-15,height-4)
                    .fontStyle = FontStyles.Bold;
            return button;
        }

        // 复用绿色确认预制。parent 为父节点，name 为实例名，label 为翻译后的文案，position 为中心坐标，
        // width 和 fontSize 为设计宽度及字号，action 为窗口内操作。返回已绑定常态与按下态的 GameButton。
        private GameButton GroupPrimary(Transform parent, string name, string label, Vector2 position, float width,
            int fontSize, Func<CancellationToken, Task> action)
        {
            var map = Object.Instantiate(presentation.groupConfirm, parent, false);
            var rect = (RectTransform)map.transform;
            rect.name = name;
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, 74);
            var caption = map.Require<GameText>("label");
            caption.fontSharedMaterial = groupInk;
            caption.enableWordWrapping = false;
            caption.fontSize = caption.fontSizeMax = fontSize;
            caption.fontSizeMin = fontSize * .65f;
            caption.enableAutoSizing = true;
            caption.text = label;
            return GroupTap(map.Require<GameButton>("button"), action);
        }

        // 为商品、头像和按钮添加触摸处理。Image bg 为点击区，Func<CancellationToken,Task> action 随窗口取消。
        // 返回 GameButton，统一经过窗口的忙碌与重复点击检查。
        private GameButton GroupTap(Image bg, Func<CancellationToken,Task> action)
        {
            bg.raycastTarget = true;
            var button = bg.gameObject.AddComponent<GameButton>();
            button.targetGraphic = bg;
            return GroupTap(button, action);
        }

        // button 为已有按钮，action 为随窗口取消的操作。返回原 GameButton，仅接入防重逻辑，保留预制的按压样式。
        private GameButton GroupTap(GameButton button, Func<CancellationToken,Task> action)
        {
            button.onClick.AddListener(() =>
            {
                if (button && button.isActiveAndEnabled && button.IsInteractable()) RunClick(action, false);
            });
            return button;
        }

        // 打开或替换选人、商店弹板。string name 是内容节点名。返回 RectTransform，含底部遮罩和窗口返回绑定。
        private RectTransform OpenGroupPanel(string name)
        {
            bool opening = openOverlay != groupLayer;
            ClearGroupPanel();
            groupRevision = Banner.revision;
            groupClosing = Banner.group.shopOnly;
            groupScope = new BindingScope(screen.Token);
            groupIcons = new HeroArtImages(characterArt, groupScope);
            openOverlay = groupLayer;
            layers.ShowOverlay(groupLayer, () => ClosePanel(screen.Token));
            // 遮罩铺满窗口，独立于内容的等比缩放。前面的面板底板负责拦截内部空白处的点击。
            var shade = GroupImage(groupLayer.transform, "Mask", null, 0, 0, 0, 0);
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            shade.color = new Color32(0, 0, 0, 224);
            GroupTap(shade, ClosePanel);
            var stage = GroupBox(groupLayer.transform, name, 0, 0, 1280, 720);
            stage.localScale = Vector3.one * Mathf.Min(1.5f, ((RectTransform)groupLayer.transform).rect.width / 1152f);
            if (opening && FadePanel != null) _ = FadePanel(groupLayer, true);
            return stage;
        }

        // 结束子页，回收头像租约、监听和动态内容。无参数，返回 void，保留父级以便重新进商店。
        private void ClearGroupPanel()
        {
            groupBack = null;
            groupScope?.Dispose();
            groupScope = null;
            groupIcons = null;
            if (!groupLayer) return;
            foreach (Transform child in groupLayer.transform)
            {
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
        }

        // 关闭整个窗口时释放组合召唤的材质、立绘和弹板。无参数，返回 void。
        private void ReleaseGroup()
        {
            ClearGroupPanel();
            ClearGroupStage();
            if (groupLayer) Object.Destroy(groupLayer);
            if (groupInk) Object.Destroy(groupInk);
        }

        // 提交已确认的三名英雄。CancellationToken token 为召唤窗口生命周期。返回 Task，成功后以新报价刷新卡池。
        private async Task SaveGroupAsync(CancellationToken token)
        {
            var current = Banner;
            if (current?.group == null || current.group.locked || current.revision != groupRevision || groupDraft.Count != 3) return;
            if (api.Pending != null) { notice.Show(L("status.recover"), screen); return; }
            try
            {
                var fresh = await api.SelectGroupAsync(current, groupDraft.ToArray(), token);
                token.ThrowIfCancellationRequested();
                ShowPanel(null);
                state = fresh;
                if (Banner?.group != null) await SwitchBanner(Banner, 0, force:true);
            }
            catch (SummonRequestException error)
            {
                ShowPanel(null);
                await ReadState(token);
                notice.Show(L(error.Code == "group_locked" ? "group.locked" : "group.changed"), screen);
            }
            catch (IOException) { notice.Show(L("status.error"), screen); }
        }

        // 使用服务器报价兑换。GroupOffer offer 为商品，int quantity 为份数，CancellationToken token 为窗口取消令牌。
        // 返回 Task，成功后刷新库存及两类货币，网络中断后重试同一交易沿用原请求号。
        private async Task ExchangeGroupAsync(GroupOffer offer, int quantity, CancellationToken token)
        {
            var banner = Banner;
            if (banner?.group?.offers?.Contains(offer) != true || banner.revision != groupRevision) return;
            string key = $"{banner.revision}/{offer.id}/{quantity}";
            if (!exchanges.TryGetValue(key, out var id)) exchanges[key] = id = Guid.NewGuid().ToString("N");
            try
            {
                var fresh = await api.ExchangeAsync(banner, id, offer.id, quantity, token);
                token.ThrowIfCancellationRequested();
                exchanges.Remove(key);
                state = fresh;
                if (Banner?.group != null) ShowGroupShop();
                else ShowPanel(null);
                notice.Show(L("group.purchased"), screen);
            }
            catch (SummonRequestException error) when (error.Status < 500)
            {
                exchanges.Remove(key);
                ShowPanel(null);
                await ReadState(token);
                notice.Show(L(error.Code switch {
                    "insufficient_group_coins" or "insufficient_powder" => "status.insufficient",
                    "inventory_full" => "group.inventory",
                    "group_limit_reached" => "group.shop.sold_out",
                    _ => "group.changed"
                }), screen);
            }
            catch (Exception error) when (error is IOException or System.Net.Http.HttpRequestException)
            {
                notice.Show(L("status.error"), screen);
            }
        }
    }
}
