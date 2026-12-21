using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Shop
{
    // Login-owned, across overlays and pages. A retry is the original command, including its quote.
    public sealed class ShopIntents
    {
        readonly Dictionary<string, ShopExchangeDto> pending = new Dictionary<string, ShopExchangeDto>(StringComparer.Ordinal);
        readonly Dictionary<string, ShopOfferDto> displays = new Dictionary<string, ShopOfferDto>(StringComparer.Ordinal);

        public ShopExchangeDto Begin(string offerId, int quantity, string revision)
        {
            if (string.IsNullOrWhiteSpace(offerId) || string.IsNullOrWhiteSpace(revision)) throw new ArgumentException("A quoted offer is required.");
            if (quantity < 1) throw new ArgumentOutOfRangeException(nameof(quantity));
            if (!pending.TryGetValue(offerId, out var command))
                pending.Add(offerId, command = new ShopExchangeDto
                    { requestId = Guid.NewGuid().ToString("N"), offerId = offerId, quantity = quantity, revision = revision });
            return Copy(command);
        }

        public ShopExchangeDto Pending(string offerId) => pending.TryGetValue(offerId, out var command) ? Copy(command) : null;

        public ShopOfferDto DisplayOffer(ShopOfferDto current)
        {
            if (current == null) throw new ArgumentNullException(nameof(current));
            return Copy(displays.TryGetValue(current.id, out var original) ? original : current);
        }

        public Task<ShopReceiptDto> SubmitOfferAsync(ShopOfferDto offer, int quantity, string revision,
            Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> send, CancellationToken token)
        {
            if (offer == null) throw new ArgumentNullException(nameof(offer));
            token.ThrowIfCancellationRequested();
            var command = Begin(offer.id, quantity, revision);
            if (!displays.ContainsKey(command.offerId)) displays.Add(command.offerId, Copy(offer));
            return SubmitAsync(command.offerId, command.quantity, command.revision, send, token);
        }

        public void Resolve(string requestId)
        {
            var offer = pending.FirstOrDefault(row => row.Value.requestId == requestId).Key;
            if (offer != null) { pending.Remove(offer); displays.Remove(offer); }
        }

        public async Task<ShopReceiptDto> SubmitAsync(string offerId, int quantity, string revision,
            Func<ShopExchangeDto, CancellationToken, Task<ShopReceiptDto>> send, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var command = Begin(offerId, quantity, revision);
            try
            {
                var receipt = await send(Copy(command), token);
                if (receipt == null || receipt.requestId != command.requestId || receipt.offerId != command.offerId ||
                    receipt.quantity != command.quantity || receipt.page?.offers == null || receipt.page.currencies == null)
                    throw new InvalidDataException("invalid_shop_receipt");
                Resolve(command.requestId);
                return receipt;
            }
            catch (IOException error) when (Definitive(error.Message))
            {
                Resolve(command.requestId);
                throw;
            }
        }

        static bool Definitive(string code) => code is "invalid_shop_offer" or "invalid_quantity" or "shop_limit" or
            "insufficient_currency" or "resource_overflow" or "request_conflict" or "quote_changed" or "cash_payment_unavailable" or
            "equipment_inventory_full";

        static ShopExchangeDto Copy(ShopExchangeDto command) => new ShopExchangeDto
            { requestId = command.requestId, offerId = command.offerId, quantity = command.quantity, revision = command.revision };

        static ShopOfferDto Copy(ShopOfferDto offer) => new ShopOfferDto
        {
            id = offer.id, name = offer.name, material = offer.material, period = offer.period,
            artifactId = offer.artifactId, endsAtUtc = offer.endsAtUtc,
            requiredRank = offer.requiredRank, durationDays = offer.durationDays, rankLocked = offer.rankLocked,
            extraRewards = offer.extraRewards?.Select(r => new ShopRewardDto { id = r.id, quantity = r.quantity }).ToArray(),
            currency = offer.currency, description = offer.description, icon = offer.icon, payment = offer.payment,
            displayPrice = offer.displayPrice, entries = offer.entries?.ToArray(), quantity = offer.quantity,
            price = offer.price, listPrice = offer.listPrice, limit = offer.limit, remaining = offer.remaining, owned = offer.owned,
            maxQuantity = offer.maxQuantity, bonusQuantity = offer.bonusQuantity
        };
    }
}
