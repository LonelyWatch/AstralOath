using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private const string MailOverlay = "mail-window";
        private MailSession mailSession;
        private Task<MailWindow> mailViewLoading;
        private MailWindow mailView;
        private GameObject mailPortal;
        private WindowFade mailFade;
        private BindingScope mailOpening;
        private Task mailRefresh, mailClosing;
        private bool mailRefreshQueued, mailReconcileQueued;
        private Task mailReconcile;
        private Func<CancellationToken, Task> reconcileMailPage;

        private void InstallMail(Func<CancellationToken, Task<string>> bearer)
        {
            views.Register<MailWindow>();
            var client = new MailApi(endpoint, bearer);
            mailSession = new MailSession(client);
            lifetime.Add(client.Dispose);
            lifetime.Add(mailSession.Dispose);
            mailSession.Invalidated += QueueMailRefresh;
            mailSession.Claimed += OnMailClaimed;
            mailSession.Uncertain += ReconcileAfterMail;
            lifetime.Add(() =>
            {
                mailSession.Invalidated -= QueueMailRefresh;
                mailSession.Claimed -= OnMailClaimed;
                mailSession.Uncertain -= ReconcileAfterMail;
                if (mailPortal) UnityEngine.Object.Destroy(mailPortal);
            });
        }

        private async Task PrepareMailAsync()
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try { await mailSession.RefreshAsync(deadline.Token); }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                Debug.LogWarning("Mail preparation: " + error.GetType().Name);
            }
            if (!token.IsCancellationRequested) _ = mailSession.ObserveAsync(token);
        }

        private void QueueMailRefresh(long version)
        {
            if (token.IsCancellationRequested || windows.IsOverlayOpen(MailOverlay)) return;
            mailRefreshQueued = true;
            if (mailRefresh == null || mailRefresh.IsCompleted) mailRefresh = RefreshMailAsync();
        }

        private async Task RefreshMailAsync()
        {
            while (mailRefreshQueued && !token.IsCancellationRequested)
            {
                mailRefreshQueued = false;
                try { await mailSession.RefreshAsync(token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception error) when (!token.IsCancellationRequested)
                {
                    Debug.LogWarning("Mail summary: " + error.GetType().Name);
                }
            }
        }

        // Login-owned receipt handling also runs when the initiating page has already closed.
        private void OnMailClaimed(MailClaimReceipt receipt)
        {
            if (token.IsCancellationRequested || receipt == null) return;
            ReconcileAfterMail();
        }

        private void ReconcileAfterMail()
        {
            if (token.IsCancellationRequested) return;
            firstReads.ReconcileInventories();
            firstReads.ReconcileEquipment();
            mailReconcileQueued = true;
            if (mailReconcile == null || mailReconcile.IsCompleted) mailReconcile = RefreshEquipmentAfterMailAsync();
        }

        private async Task RefreshEquipmentAfterMailAsync()
        {
            while (mailReconcileQueued && !token.IsCancellationRequested)
            {
                mailReconcileQueued = false;
                var refresh = reconcileMailPage;
                try
                {
                    await mailSession.RefreshAsync(token);
                    // Reload the existing binder; rebuilding the page would discard its selection and scroll.
                    if (refresh != null) await refresh(token);
                }
                catch (OperationCanceledException) { }
                catch (Exception error) when (!token.IsCancellationRequested)
                {
                    Debug.LogWarning("Mail inventory calibration: " + error.GetType().Name);
                }
            }
        }

        private async Task ShowPageWithMail(Func<BindingScope, Task> open, bool waitForReadyFrame = false)
        {
            await windows.ShowPageAsync(async scope =>
            {
                var bound = new HashSet<BindingMap>();
                var chatBound = new HashSet<BindingMap>();
                _ = RefreshAccountWalletAsync(scope.Token);
                // Cached pages and newly attached content may both carry headers.
                // Traverse the hierarchy once per phase, sharing the snapshot across binders.
                BindingMap[] BindEntries()
                {
                    var entries = parent.GetComponentsInChildren<BindingMap>(true);
                    BindMailEntries(entries, scope, bound);
                    BindChatEntries(entries, scope, chatBound);
                    return entries;
                }
                BindEntries();
                await open(scope);
                scope.Token.ThrowIfCancellationRequested();
                BindAccountHeaders(scope, BindEntries());
                if (waitForReadyFrame) await WaitForReadyFrameAsync(scope.Token);
            });
        }

        private static async Task WaitForReadyFrameAsync(CancellationToken owner)
        {
            owner.ThrowIfCancellationRequested();
            Canvas.ForceUpdateCanvases();
            int readyFrame = Time.frameCount;
            do
            {
                await Task.Yield();
                owner.ThrowIfCancellationRequested();
            } while (Time.frameCount == readyFrame);
        }

        private void BindMailEntries(BindingMap[] entries, BindingScope scope, HashSet<BindingMap> bound)
        {
            if (mailSession == null) return;
            foreach (var map in entries)
            {
                if (map.name != global::AstralOath.Client.Core.NodeLabel.Format("MailEntry") || (mailPortal && map.transform.IsChildOf(mailPortal.transform)) || !bound.Add(map)) continue;
                MailEntryBinder.Bind(map, scope, mailSession, OpenMailAsync);
            }
        }

        private async Task<MailWindow> LoadMailViewAsync()
        {
            if (!mailPortal)
            {
                mailPortal = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Mail overlay"), typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasGroup));
                var rect = (RectTransform)mailPortal.transform;
                rect.SetParent(parent, false);
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var canvas = mailPortal.GetComponent<Canvas>();
                canvas.overrideSorting = true;
                canvas.sortingOrder = 100;
                mailPortal.SetActive(false);
            }
            return await views.CreateAsync<MailWindow>(assets, mailPortal.transform, lifetime);
        }

        /// <summary>MailWindowBinder binder 为本次窗口，BindingScope scope 绑定缩略图租期，RookieRewardArt rewards 可为空。
        /// 返回 void，按邮件实际内容复用头像、神器和背包原图，不加载无关角色。</summary>
        private void BindMailIcons(MailWindowBinder binder, BindingScope scope, Home.RookieRewardArt rewards)
        {
            var icons = new Dictionary<string,Sprite>(StringComparer.Ordinal);
            bool foundInventory = false;
            binder.ExtraItemIcon = id => id != null && icons.TryGetValue(id,out var icon) ? icon : rewards ? rewards.Icon(id) : null;
            binder.PrepareRewardArt = async items =>
            {
                var missing = items.Where(item => item != null && !string.IsNullOrEmpty(item.icon) &&
                    !icons.ContainsKey(item.icon)).ToArray();
                var heroes = missing.Where(item => item.kind == "hero").ToArray();
                if (heroes.Length > 0)
                {
                    var characters = await pages.CharacterArt.Get();
                    scope.Token.ThrowIfCancellationRequested();
                    var faces = await characters.AcquireThumbnailsAsync(heroes.Select(item => item.key),scope);
                    scope.Token.ThrowIfCancellationRequested();
                    foreach (var item in heroes) icons[item.icon] = faces.Get(item.key);
                }
                if (missing.Any(item => item.kind == "artifact"))
                {
                    var artifacts = await pages.Artifacts.Get();
                    scope.Token.ThrowIfCancellationRequested();
                    foreach (var item in missing.Where(item => item.kind == "artifact"))
                        icons[item.icon] = artifacts.Find(item.key)?.combatIcon;
                }
                if (!foundInventory && missing.Any(item => item.icon == "token_pvpgold" ||
                    item.kind == "material" && item.key != null && item.key.StartsWith("ma_",StringComparison.Ordinal) &&
                    (!rewards || !rewards.Icon(item.icon))))
                {
                    var inventory = await pages.Inventory.Get();
                    scope.Token.ThrowIfCancellationRequested();
                    foreach (var image in inventory.Root.GetComponentsInChildren<Image>(true))
                        if (image.sprite) icons.TryAdd(SourceAssetKey.Of(image.sprite),image.sprite);
                    foundInventory = true;
                }
            };
        }

        // binder（MailWindowBinder）为本次邮箱，cards（Home.GearCardArt）为背包使用的图册。返回 void。
        // 固定奖励仍按模板查图。自定义装备同时传入实际掉落条件，选图为空或当前版本缺图时按普通装备回退。
        private static void BindMailGear(MailWindowBinder binder, Home.GearCardArt cards)
        {
            if (!cards) return;
            binder.ConfigureGearCards(reward =>
            {
                var gear = reward.equipment;
                if (gear == null || reward.key?.StartsWith("mail_",StringComparison.Ordinal) != true)
                    return cards.TemplateIcon(reward.key);
                return cards.Icon(new Home.EquipmentInventoryItem
                {
                    templateId = reward.key, itemLevel = gear.itemLevel, grade = gear.grade,
                    setId = gear.setId, slot = gear.slot, displayIcon = gear.displayIcon
                });
            });
        }

        /// <summary>CancellationToken cancellation 为调用页面的取消令牌。返回 Task，为本次邮箱打开装配资源和交互。</summary>
        private async Task OpenMailAsync(CancellationToken cancellation)
        {
            if (windows.IsOverlayOpen(MailOverlay)) return;
            if (mailViewLoading == null || mailViewLoading.IsCanceled || mailViewLoading.IsFaulted)
                mailViewLoading = LoadMailViewAsync();
            var heroes = pages.Heroes.Get();
            var rewardArt = OptionalRookieArt();
            await Task.WhenAll(mailViewLoading, heroes, rewardArt);
            cancellation.ThrowIfCancellationRequested();
            if (windows.IsOverlayOpen(MailOverlay)) return;
            var loaded = await mailViewLoading;
            var cards = (await heroes).gearCards;
            var rewards = await rewardArt;
            mailView = loaded;
            Task initialize = Task.CompletedTask;
            windows.ShowOverlay(MailOverlay, scope =>
            {
                mailOpening = scope;
                mailPortal.SetActive(true);
                mailFade = WindowFade.ForPanel(mailPortal.GetComponent<CanvasGroup>(), scope.Token);
                _ = mailFade.EnterAsync(.25f);
                scope.Add(() =>
                {
                    if (mailOpening == scope) mailOpening = null;
                    loaded.Hide();
                    if (mailPortal) mailPortal.SetActive(false);
                });
                foreach (var map in loaded.Root.GetComponentsInChildren<BindingMap>(true).Where(item => item.name == global::AstralOath.Client.Core.NodeLabel.Format("MailEntry")))
                    MailEntryBinder.BindCounter(map, scope, mailSession);
                HeaderItems(scope).BindMail(loaded.Map);
                loaded.UseContainerTransition();
                var binder = new MailWindowBinder(loaded, scope, locale, mailSession,
                    () => { if (mailClosing == null || mailClosing.IsCompleted) mailClosing = CloseMailAsync(scope); },
                    (receipt, ct) => Task.CompletedTask);
                binder.PresentReward = ShowTransferReward;
                BindMailIcons(binder, scope, rewards);
                BindMailGear(binder, cards);
                var entries = loaded.Root.GetComponentsInChildren<BindingMap>(true);
                BindChatEntries(entries, scope, new HashSet<BindingMap>(), pageHeaders: false);
                BindMenuHeaders(scope, entries, mail: true);
                initialize = binder.InitializeAsync(scope.Token);
            });
            try { await initialize; }
            catch { windows.CloseOverlay(MailOverlay); throw; }
        }

        private async Task CloseMailAsync(BindingScope opening)
        {
            try
            {
                await mailFade.ExitAsync();
                if (mailOpening != opening) return;
                windows.CloseOverlay(MailOverlay);
            }
            catch (OperationCanceledException) when (opening.Token.IsCancellationRequested || token.IsCancellationRequested) { }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                Debug.LogWarning("Mail close: " + error.GetType().Name);
            }
        }
    }
}
