using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Dungeons
{
    internal static class DungeonUiBits
    {
        internal static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
        internal static BindingMap Clone(BindingMap template, BindingScope scope, string name)
        {
            var row = Object.Instantiate(template, template.transform.parent, false);
            var root = row.gameObject;
            root.name = name;
            root.SetActive(true);
            // Battle scene teardown can destroy the component before this scope closes.
            scope.Add(() => Release(root));
            return row;
        }
        internal static void Release(GameObject value)
        {
            if (!value) return;
            value.SetActive(false);
            if (Application.isPlaying) Object.Destroy(value); else Object.DestroyImmediate(value);
        }
        internal static void Sprite(Image image, Sprite sprite)
        { image.sprite = sprite; image.enabled = sprite; }
        // row（BindingMap）为新克隆的普通奖励格，item（DungeonItemDto）为服务端物品，services（DungeonUiServices）提供副本图标与品质框。返回 void，金币沿用预制的中性底图。
        internal static void Reward(BindingMap row, DungeonItemDto item, DungeonUiServices services)
        {
            var tile = row.Require<BindingMap>("item");
            var frame = services.RewardFrame?.Invoke(item.id) ?? tile.Require<Image>("frame").sprite;
            RewardItemBinder.Show(tile, null, item.id, services.RewardIcon?.Invoke(item.id),
                item.quantity.ToString("N0", CultureInfo.InvariantCulture), frame: frame);
        }

        // row（BindingMap）为装备格，item（DungeonItemDto）为结算装备，services（DungeonUiServices）为副本图集服务。返回 void，单件装备仅显示等级和套装角标。
        internal static void Equipment(BindingMap row, DungeonItemDto item, DungeonUiServices services)
        {
            Sprite(row.Require<Image>("icon"), services.RewardIcon?.Invoke(item.id));
            Sprite(row.Require<Image>("frame"), services.RewardFrame?.Invoke(item.id));
            row.Require<GameText>("quantity").text = item.quantity == 1 ? string.Empty : Number(item.quantity);
            var level = row.Require<GameText>("level"); level.gameObject.SetActive(item.itemLevel > 0);
            level.text = item.itemLevel > 0 ? Number(item.itemLevel) : "";
            var set = row.Require<Image>("setIcon");
            set.gameObject.SetActive(item.itemLevel > 0 && item.setIcon); Sprite(set, item.setIcon);
        }
        internal static void Visible(GameObject panel, bool visible)
        {
            // A page-local panel must not tear down GameButton bindings when temporarily covered.
            panel.SetActive(true);
            var group = panel.GetComponent<CanvasGroup>();
            if (!group) group = panel.AddComponent<CanvasGroup>();
            group.alpha = visible ? 1 : 0; group.interactable = group.blocksRaycasts = visible;
            var events = EventSystem.current;
            if (!visible && events && events.currentSelectedGameObject &&
                events.currentSelectedGameObject.transform.IsChildOf(panel.transform)) events.SetSelectedGameObject(null);
        }

        // Layout owns a design-sized rectangle; backgrounds independently fill the viewport.
        internal static void Fit(UIBaseView view, RectTransform layout, BindingScope scope)
        {
            void Paint()
            {
                if (!view.Root || !layout) return;
                var size = ((RectTransform)view.Root.transform).rect.size;
                float scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
                layout.localScale = Vector3.one * Mathf.Max(.001f, scale);
            }
            Canvas.willRenderCanvases += Paint; scope.Add(() => Canvas.willRenderCanvases -= Paint); Paint();
        }

        internal static async Task<T> Request<T>(BindingScope scope, GameText status, ILocaleService locale,
            Func<CancellationToken, Task<T>> operation)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            status.text = "";
            try
            {
                return await DelayedLoadingHint.RunAsync(async () =>
                {
                    var task = operation(timeout.Token);
                    var canceled = Task.Delay(Timeout.Infinite, wait.Token);
                    if (await Task.WhenAny(task, canceled) != task)
                    {
                        // Services own cancellation; observe an uncooperative late fault without touching Unity.
                        _ = task.ContinueWith(t => { var ignored = t.Exception; }, CancellationToken.None,
                            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                        timeout.Token.ThrowIfCancellationRequested();
                    }
                    var result = await task;
                    timeout.Token.ThrowIfCancellationRequested();
                    return result;
                }, () => { if (status && !scope.Token.IsCancellationRequested) status.text = locale.Resolve("dungeon.loading"); }, timeout.Token);
            }
            catch (OperationCanceledException) when (!scope.Token.IsCancellationRequested)
            { if (status) status.text = locale.Resolve("dungeon.timeout"); return default; }
            catch (IOException) when (!scope.Token.IsCancellationRequested)
            { if (status) status.text = locale.Resolve("dungeon.network"); return default; }
            finally { wait.Cancel(); }
        }
    }
}
