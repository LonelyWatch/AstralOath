using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private async Task RefreshAccountWalletAsync(CancellationToken page)
        {
            if (mailSession == null || page.IsCancellationRequested || token.IsCancellationRequested) return;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, page);
            deadline.CancelAfter(TimeSpan.FromSeconds(5));
            try { await mailSession.RefreshAsync(deadline.Token); }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
            catch (Exception error) { Debug.LogWarning("Account wallet refresh: " + error.GetType().Name); }
        }

        private HomePagePreparation.Resource<GameObject> headerTooltip;

        private HeaderItemBinder HeaderItems(BindingScope scope)
        {
            headerTooltip ??= new HomePagePreparation.Resource<GameObject>(() =>
                assets.LoadAsync<GameObject>("common/item-tooltip", lifetime));
            return new HeaderItemBinder(scope, headerTooltip.Get, locale.Resolve, mailSession);
        }

        private readonly HashSet<GameButton> menuLaunchers = new HashSet<GameButton>();

        // Mail lives in its own cached portal. Only its opening may own those buttons.
        private void BindMenuHeaders(BindingScope scope, BindingMap[] entries, bool mail = false)
        {
            var actions = entries.Where(entry => entry.name == NodeLabel.Format("ActionMore") &&
                (mail || !mailPortal || !entry.transform.IsChildOf(mailPortal.transform))).ToArray();
            foreach (var entry in actions)
            {
                var button = HomeMoreMenuBinder.BindHeader(entry, scope, OpenMore);
                if (button && menuLaunchers.Add(button)) scope.Add(() => menuLaunchers.Remove(button));
            }
            BindFriendMenuDots(actions, scope);
        }

        private void BindAccountHeaders(BindingScope scope, BindingMap[] entries)
        {
            BindMenuHeaders(scope, entries);
            var headers = entries
                .Where(map => AccountHeader.TryGetPage(map, out _)).ToArray();
            var items = HeaderItems(scope);
            foreach (var header in headers)
            {
                items.BindAccount(header);
                AccountHeader.TryGetPage(header, out var page);
                foreach (string resource in new[] { "flags", "energy", "crystals" })
                {
                    var walletToken = header.Require<GameObject>(resource + "Token").GetComponent<BindingMap>();
                    var buyButton = walletToken.Require<GameButton>("button");
                    buyButton.KeepBrightnessOnPress = true;
                    buyButton.BindBack(scope, () => OpenWalletBuyAsync(resource, scope.Token));
                }
                // HomeWindowBinder already owns these three buttons on its home instance.
                if (page != AccountHeaderPage.Home && page != AccountHeaderPage.TowerFormation)
                {
                    var bag=header.Require<GameButton>("bag");
                    var more=header.Require<GameButton>("more");
                    var bell=header.Require<GameButton>("notifications");
                    bag.FeedbackSound=GameUiFeedback.Sound.InventoryOpen;
                    bag.BindBack(scope,()=>OpenInventory(false,scope.Token));
                    more.FeedbackSound=GameUiFeedback.Sound.Silent;
                    more.BindBack(scope,()=>OpenMore(scope.Token));
                    bell.BindBack(scope,()=>ShowFeatureNoticeAsync(locale.Resolve("shop.nav.bell"),SocialLabels.Text("unavailable"),scope.Token));
                    header.Require<GameButton>("help").BindBack(scope,()=>
                        ShowHelpAsync(helpShortcut?.Invoke()??HeaderHelp(page),scope.Token));
                }
            }
            if (mailSession == null || headers.Length==0) return;
            void PaintWallet(MailSummary summary)
            {
                foreach (var header in headers)
                {
                    if (!header) continue;
                    var wallet=summary?.balances;
                    AccountHeader.Amount(header,"flags",wallet?.flags,wallet?.flagCap);
                    AccountHeader.Amount(header,"conquest",wallet?.conquestPoints);
                    AccountHeader.Amount(header,"energy",summary?.energy?.balance,summary?.energy?.naturalCap);
                    AccountHeader.Amount(header,"gold",wallet?.gold);
                    AccountHeader.Amount(header,"crystals",wallet?.crystals);
                }
            }
            PaintWallet(mailSession.Summary);
            mailSession.Changed+=PaintWallet;
            scope.Add(()=>mailSession.Changed-=PaintWallet);
        }
    }
}
