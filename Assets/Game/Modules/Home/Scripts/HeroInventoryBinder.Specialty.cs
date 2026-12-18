using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        const string SpecialtyOverlay = "home/hero-specialty";
        const string SpecialtyText = GrowthPrefix + "specialty.";
        public Func<Func<Task>, CancellationToken, Task> SpecialtyTransition { get; set; }
        Task portraitReady = Task.CompletedTask;
        int formRevision;
        readonly SemaphoreSlim formGate = new SemaphoreSlim(1, 1);
        bool switchingForm => formGate.CurrentCount == 0;
        BindingMap formHeader;

        void BindSpecialty(BindingScope owner)
        {
            var button = Inv<GameButton>("specialtyButton");
            var modal = Inv<GameObject>("specialtyModal");
            modal.SetActive(false);
            button.gameObject.SetActive(false);
            formHeader = view.Root.GetComponentsInChildren<BindingMap>(true).FirstOrDefault(map =>
                map.name == NodeLabel.Format(AccountHeader.InstancePrefix + AccountHeaderPage.Hero));
            // The button is hidden when changing tabs or selecting a non-specialty hero.
            button.BindBack(owner, OnSpecialty);
            owner.Add(() =>
            {
                if (modal) modal.SetActive(false);
                if (button) button.gameObject.SetActive(false);
                formHeader = null;
                portraitReady = Task.CompletedTask;
            });
        }

        void PaintSpecialty()
        {
            if (!roster || !growth) return;
            var button = Inv<GameButton>("specialtyButton");
            bool available = overview && !expanded && growthApi != null && SpecialtyTransition != null &&
                growthState?.OffersSpecialty(selected) == true && artwork.ContainsKey(growthState.specialty.targetHeroId);
            button.gameObject.SetActive(available);
            if (!available) return;
            var quote = growthState.specialty;
            Inv<GameText>("specialtyLabel").text = locale.Resolve(SpecialtyText +
                (quote.specialized ? "restore" : quote.unlocked ? "change" : "unlock"));
            if (formHeader) AccountHeader.Amount(formHeader, "crystals", quote.skyStones);
        }

        Task OnSpecialty()
        {
            if (sending || switchingForm || GrowthOverlayVisible || !overview || expanded ||
                growthState?.OffersSpecialty(selected) != true || SpecialtyTransition == null)
                return Task.CompletedTask;
            growthTooltip.Hide();
            Scroll.StopMovement();
            if (growthState.specialty.unlocked) return SwitchForm(growthState);
            ShowSpecialtyDialog(growthState);
            return Task.CompletedTask;
        }

        void ShowSpecialtyDialog(HeroGrowthState state, string error = null)
        {
            var panel = Inv<BindingMap>("specialtyConfirm");
            var cancel = panel.Require<GameButton>("cancel");
            var confirm = panel.Require<GameButton>("confirm");
            var body = panel.Require<GameText>("body");
            var title = panel.Require<GameText>("title");
            rosterWindows.ShowOverlay(SpecialtyOverlay, opening =>
            {
                panels.OpenScoped(Inv<GameObject>("specialtyModal"), opening);
                cancel.Bind(opening, _ =>
                {
                    if (!switchingForm) rosterWindows.CloseOverlay(SpecialtyOverlay);
                    return Task.CompletedTask;
                });
                confirm.Bind(opening, _ => SwitchForm(state));
            });
            cancel.interactable = true;
            view.ShowSpecialtyActions(error == null);
            panel.Require<GameText>("cancelLabel").text = locale.Resolve(error == null ? "arena.cancel" : SpecialtyText + "close");
            panel.Require<GameText>("confirmLabel").text = locale.Resolve("arena.confirm");
            if (error != null)
            {
                title.text = locale.Resolve(SpecialtyText + "failed");
                body.text = locale.Resolve(SpecialtyText + error);
                return;
            }

            var quote = state.specialty;
            string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
            title.text = GameText.Format(locale, SpecialtyText + "title", Name(selected), artwork[quote.targetHeroId].name);
            body.text = GameText.Format(locale, SpecialtyText + "cost", Number(quote.cost), Number(quote.skyStones)) +
                "\n" + locale.Resolve(SpecialtyText + "hint");
            confirm.interactable = quote.skyStones >= quote.cost;
            if (!confirm.interactable)
                body.text += "\n" + GameText.Format(locale, SpecialtyText + "short", Number(quote.cost - quote.skyStones));
        }

        async Task SwitchForm(HeroGrowthState state)
        {
            var owner = screen;
            if (owner == null || switchingForm || sending || state != growthState) return;
            var command = state.SpecialtyCommand(selected);
            if (command == null) return;
            var token = owner.Token;
            var panel = Inv<BindingMap>("specialtyConfirm");
            var cancel = panel.Require<GameButton>("cancel");
            var inputs = view.Roster.GetComponent<CanvasGroup>();
            if (!inputs) inputs = view.Roster.AddComponent<CanvasGroup>();
            bool interactive = inputs.interactable;
            if (!formGate.Wait(0)) return;
            ++growthRead;
            ++formRevision;
            try
            {
                inputs.interactable = false;
                cancel.interactable = false;
                var result = await DelayedLoadingHint.RunAsync(
                    () => SubmitSpecialty(state, command, token),
                    () =>
                    {
                        var label = state.specialty.unlocked ? Inv<GameText>("specialtyLabel") : panel.Require<GameText>("body");
                        label.text = locale.Resolve(SpecialtyText + "busy");
                    }, token);
                token.ThrowIfCancellationRequested();
                if (result == null) return;
                await SpecialtyTransition(async () =>
                {
                    token.ThrowIfCancellationRequested();
                    rosterWindows.CloseOverlay(SpecialtyOverlay);
                    ApplyHeroForm(result);
                    // Wait for the leased portrait, with a bounded fallback for slow resource loads.
                    await Task.WhenAny(portraitReady, Task.Delay(3000, token));
                    token.ThrowIfCancellationRequested();
                    await Task.Yield();
                }, token);
                if(selected?.instanceId==result.instanceId && selected.representative)
                    await RefreshRepresentative(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                formGate.Release();
                if (inputs) inputs.interactable = interactive;
                if (cancel) cancel.interactable = true;
            }
        }

        async Task<HeroGrowthState> SubmitSpecialty(HeroGrowthState state, HeroGrowthCommand command, CancellationToken token)
        {
            bool Completed(HeroGrowthState response) => response?.instanceId == state.instanceId &&
                response.heroId == command.targetHeroId && response.specialty?.unlocked == true &&
                response.specialty.targetHeroId == state.heroId;

            try
            {
                var result = await growthApi.ApplyGrowthAsync(state.instanceId, command, token);
                if (Completed(result)) return result;
                throw new InvalidDataException("Unexpected specialty state.");
            }
            catch (Exception ex) when (IsFormReadFailure(ex))
            {
                token.ThrowIfCancellationRequested();
                // A lost reply can follow a committed payment. Only read back, never POST a second time.
                HeroGrowthState current = null;
                try { current = await growthApi.FetchGrowthAsync(state.instanceId, token); }
                catch (Exception failure) when (IsFormReadFailure(failure)) { }
                token.ThrowIfCancellationRequested();
                if (Completed(current))
                {
                    // An eviction on timeout can race the commit and cache the old form.
                    growthApi.NotifyGrowthChanged();
                    return current;
                }

                growthState = current?.instanceId == state.instanceId && current.heroId == state.heroId ? current : null;
                selectedGrowthId = growthState?.instanceId;
                PaintSpecialty();
                ShowSpecialtyDialog(state, (ex as HeroGrowthRejectedException)?.Code switch
                {
                    "specialty_squad_conflict" => "squad",
                    "insufficient_currency" => "insufficient",
                    "specialty_quote_changed" => "refresh",
                    _ => "network"
                });
                return null;
            }
        }

        static bool IsFormReadFailure(Exception error) => error is IOException or HttpRequestException
            or InvalidDataException or OperationCanceledException;

        void ApplyHeroForm(HeroGrowthState state)
        {
            var item = snapshot?.heroes?.FirstOrDefault(h => h.instanceId == state.instanceId);
            if (item == null) return;
            item.templateId = state.heroId;
            item.level = state.level;
            item.stars = state.stars;
            item.awakenings = state.awakenings;
            selectedGrowthId = preferredRosterId = state.instanceId;
            growthState = state;
            var query = view.Search.text.Trim();
            if (query.Length > 0 && Name(item).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
            {
                view.Search.SetTextWithoutNotify("");
                PaintRosterSearchCaption();
            }
            // Preserve filters and sorting unless the new skill set would hide this instance.
            if (!RosterHeroes(new[] { item }, "").Any()) ResetRosterFilterValues();
            Refresh(resetScroll: true, revealSelected: true);
        }
    }
}
